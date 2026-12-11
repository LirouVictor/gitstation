using GitStation.Core.Historico;
using GitStation.Core.Operacoes.CherryPick;

namespace GitStation.Tests.NucleoGit;

public sealed class CherryPickTests : NucleoGitBase
{
    /// <summary>feat tem 3 commits; o primeiro já foi aplicado na main com outro hash.</summary>
    void MontarFeat()
    {
        Repo.Rodar("checkout", "-b", "feat");
        Repo.Commitar("f1.txt", "f1\n", "VENDAS-1 cria f1");
        Repo.Commitar("o.txt", "o\n", "VENDAS-2 outro");
        Repo.Commitar("f3.txt", "f3\n", "vendas-1 cria f3");
        Repo.Rodar("push", "origin", "feat");
        Repo.Rodar("checkout", "main");
        Repo.Rodar("cherry-pick", "feat~2");
    }

    [Fact]
    public async Task Previa_ignora_o_que_ja_foi_aplicado_por_patch_id_e_nao_diferencia_caixa()
    {
        MontarFeat();

        var plano = (await Preparador().PrepararAsync([Projeto], "VENDAS-1")).Single();

        plano.Falha.Should().BeNull();
        plano.Commits.Select(c => c.Assunto).Should().Equal("vendas-1 cria f3");
        plano.Commits[0].Origem.Should().Contain("feat");
        plano.Destino.Should().Be("main (branch atual)");
    }

    [Fact]
    public async Task Commit_repetido_em_duas_branches_aparece_uma_vez()
    {
        MontarFeat();
        Repo.Rodar("checkout", "-b", "hotfix", "main");
        Repo.Rodar("cherry-pick", "feat");
        Repo.Rodar("push", "origin", "hotfix");
        Repo.Rodar("checkout", "main");

        var plano = (await Preparador().PrepararAsync([Projeto], "VENDAS-1")).Single();

        plano.Commits.Should().ContainSingle(c => c.Assunto == "vendas-1 cria f3");
    }

    [Fact]
    public async Task Destino_tag_ou_branch_inexistente_continuam_invalidos_em_detached()
    {
        Repo.Rodar("tag", "t1");
        Repo.Rodar("checkout", "--detach");

        (await Preparador().PrepararAsync([Projeto], "x", "t1")).Single().Falha.Should().Contain("é uma tag");
        (await Preparador().PrepararAsync([Projeto], "x", "naoexiste")).Single().Falha.Should().Contain("não existe");
    }

    [Fact]
    public async Task Busca_por_nome_prepara_e_aplica_no_commit_atual_em_detached()
    {
        MontarFeat();
        var antes = DestacarHead();
        var plano = (await Preparador().PrepararAsync([Projeto], "VENDAS-1")).Single();

        plano.HeadDestacado.Should().Be(antes);
        plano.Destino.Should().Contain("detached HEAD").And.Contain(antes[..9]);
        plano.Commits.Select(c => c.Assunto).Should().Equal("vendas-1 cria f3");
        var resultado = await CherryPick().ExecutarAsync(new OpcoesDeCherryPick([plano]));

        Unico(resultado).Situacao.Should().Be(Situacao.Ok);
        Repo.BranchAtual.Should().Be("HEAD");
        Repo.Rodar("rev-parse", "HEAD^").Should().Be(antes);
        Repo.Rodar("rev-parse", "main").Should().Be(antes);
        resultado.Valor.Observacoes.Should().Contain(o => o.Texto.Contains("crie uma branch"));
    }

    [Fact]
    public async Task Commit_marcado_no_historico_e_aplicado_com_destino_vazio_em_detached()
    {
        MontarFeat();
        var antes = DestacarHead();
        var hash = Repo.Rodar("rev-parse", "feat");
        var commit = new CommitLinha(hash, "Autor", "", "vendas-1 cria f3", "", DateTime.Now);
        var plano = await Preparador().DeCommitsAsync(Projeto, [commit], " ");

        plano.HeadDestacado.Should().Be(antes);
        Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick([plano], " "))).Situacao.Should().Be(Situacao.Ok);
        Repo.BranchAtual.Should().Be("HEAD");
        Assunto().Should().Be(commit.Assunto);
        Repo.Rodar("rev-parse", "main").Should().Be(antes);
    }

    [Theory]
    [InlineData("main", null)]
    [InlineData("--detach", "main^")]
    public async Task Plano_para_detached_recusa_troca_do_head_durante_a_confirmacao(string alvo, string? revisao)
    {
        MontarFeat();
        DestacarHead();
        var plano = (await Preparador().PrepararAsync([Projeto], "VENDAS-1")).Single();
        string? headNaConfirmacao = null;
        Dialogos.AoConfirmar = _ =>
        {
            Repo.Rodar(revisao is null ? ["checkout", alvo] : ["checkout", alvo, revisao]);
            headNaConfirmacao = Repo.Rodar("rev-parse", "HEAD");
        };

        var item = Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick([plano])));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("HEAD mudou");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(headNaConfirmacao);
    }

    string DestacarHead()
    {
        Repo.Rodar("checkout", "--detach");
        return Repo.Rodar("rev-parse", "HEAD");
    }

    [Fact]
    public async Task Sem_commits_o_plano_fica_vazio_e_o_resumo_avisa()
    {
        var plano = (await Preparador().PrepararAsync([Projeto], "nao-existe-xyz")).Single();

        plano.Commits.Should().BeEmpty();
        Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick([plano]))).Situacao.Should().Be(Situacao.Aviso);
    }

    [Fact]
    public async Task Aplica_com_x_e_registra_a_origem()
    {
        MontarFeat();
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-1");

        var item = Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano)));

        item.Situacao.Should().Be(Situacao.Ok);
        item.Mensagem.Should().Be("1 aplicado, 0 pulados, 0 não executados");
        Assunto().Should().Be("vendas-1 cria f3");
        Repo.Rodar("log", "-1", "--format=%b").Should().Contain("cherry picked from commit");
    }

    void MontarConflito()
    {
        Repo.Rodar("checkout", "-b", "feat");
        Repo.Commitar("README.md", "feat\n", "VENDAS-9 altera readme");
        Repo.Rodar("push", "origin", "feat");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("README.md", "main\n", "main muda readme");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Conflito_resolvido_e_continuar_conclui_o_commit(bool destacado)
    {
        MontarConflito();
        if (destacado) DestacarHead();
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-9");
        Resolvedor.Decisao = _ =>
        {
            Repo.Rodar("checkout", "--theirs", "--", "README.md");
            Repo.Rodar("add", "README.md");
            return DecisaoDeConflito.Continuar;
        };

        var item = Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano)));

        Resolvedor.Perguntas.Should().Be(1);
        item.Situacao.Should().Be(Situacao.Ok);
        Repo.BranchAtual.Should().Be(destacado ? "HEAD" : "main");
        Assunto().Should().Be("VENDAS-9 altera readme");
        File.ReadAllText(Arquivo("README.md")).Should().Be("feat\n");
    }

    [Fact]
    public async Task Pular_segue_sem_o_commit_e_deixa_o_repositorio_limpo()
    {
        MontarConflito();
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-9");
        Resolvedor.Decisao = _ => DecisaoDeConflito.Pular;

        var item = Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano)));

        item.Situacao.Should().Be(Situacao.Aviso);
        Assunto().Should().Be("main muda readme");
        Repo.Rodar("status", "--short").Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Abortar_limpa_o_estado_e_interrompe_o_lote(bool destacado)
    {
        MontarConflito();
        var antes = destacado ? DestacarHead() : Repo.Rodar("rev-parse", "HEAD");
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-9");

        var r = await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano));

        var item = Unico(r);
        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("1 não executado");
        r.Valor.Interrompido.Should().BeTrue();
        Repo.BranchAtual.Should().Be(destacado ? "HEAD" : "main");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(antes);
        Repo.Rodar("status", "--short").Should().BeEmpty();
        (await Consultas.RefVerificaAsync(Repo.Caminho, "CHERRY_PICK_HEAD")).Should().BeFalse();
    }

    [Fact]
    public async Task Continuar_depois_de_abortar_por_fora_refaz_o_mesmo_commit()
    {
        MontarConflito();
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-9");
        Resolvedor.Decisao = _ =>
        {
            if (Resolvedor.Perguntas == 1)
            {
                Repo.Rodar("cherry-pick", "--abort");
                return DecisaoDeConflito.Continuar;
            }

            Repo.Rodar("checkout", "--theirs", "--", "README.md");
            Repo.Rodar("add", "README.md");
            return DecisaoDeConflito.Continuar;
        };

        await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano));

        Resolvedor.Perguntas.Should().Be(2);
        Assunto().Should().Be("VENDAS-9 altera readme");
    }

    [Fact]
    public async Task Destino_informado_troca_para_a_branch_e_aplica_la()
    {
        MontarFeat();
        Repo.Rodar("branch", "-D", "develop");
        var plano = await Preparador().PrepararAsync([Projeto], "VENDAS-2", "develop");

        var item = Unico(await CherryPick().ExecutarAsync(new OpcoesDeCherryPick(plano, "develop")));

        item.Situacao.Should().Be(Situacao.Ok);
        Repo.BranchAtual.Should().Be("develop");
        Assunto().Should().Be("VENDAS-2 outro");
    }
}
