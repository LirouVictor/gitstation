using GitStation.Core.Configuracoes;
using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Operacoes.CriarBranch;

namespace GitStation.Tests.NucleoGit;

public sealed class CriarBranchTests : NucleoGitBase
{
    CriarBranchEmLote Operacao() => new(Projetos, Dialogos, Progresso, GitExec, Consultas);

    [Theory]
    [InlineData("base-local", true)]
    [InlineData("base-tag", true)]
    [InlineData("base-tag", false)]
    public async Task Base_explicita_alinha_destino_quando_a_regra_esta_ligada(string basePedida, bool ligada)
    {
        using var dependencia = RepositorioDescartavel.Criar();
        var destino = dependencia.ComoProjeto("dependencia");
        Projetos.Adicionar(destino);
        var commitDaTag = dependencia.Rodar("rev-parse", "HEAD");
        dependencia.Rodar("tag", "5.060");
        dependencia.Commitar("depois.txt", "versão mais nova", "depois da tag");
        var commitAnterior = dependencia.Rodar("rev-parse", "HEAD");

        Repo.Rodar("checkout", "-b", "base-local");
        Repo.Commitar("pom.xml", "<project><properties><version>5.060</version></properties></project>", "versão da base");
        var commitDaBase = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("tag", "base-tag");
        Repo.Rodar("checkout", "main");

        var configuracoes = new ServicoDeConfiguracoes(new PastaDeDados(Path.Combine(Repo.Raiz, "configuracao-do-teste")));
        configuracoes.Salvar(new()
        {
            RegraDeCheckout = RegraDeCheckout.Com(ligada, [new() { Origens = [Projeto.Nome], ProjetoDestino = destino.Caminho }]),
        }).EhOk.Should().BeTrue();
        var alinhamento = new AlinhamentoDeCheckout(configuracoes, Projetos, GitExec, Consultas, Dialogos);
        var operacao = new CriarBranchEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas, alinhamento);

        var resultado = await operacao.ExecutarAsync(new OpcoesDeCriarBranch("nova", basePedida));

        resultado.EhOk.Should().BeTrue(resultado.ToString());
        Repo.BranchAtual.Should().Be("nova");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(commitDaBase);
        Dialogos.Previas.Should().HaveCount(ligada ? 1 : 0);
        resultado.Valor.Itens.Should().HaveCount(ligada ? 2 : 1);
        dependencia.Rodar("rev-parse", "HEAD").Should().Be(ligada ? commitDaTag : commitAnterior);
    }

    [Fact]
    public async Task Base_no_origin_com_publicacao_acompanha_a_propria_branch()
    {
        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("nova", "develop", Publicar: true)));

        item.Situacao.Should().Be(Situacao.Ok);
        item.Mensagem.Should().Contain("criada e publicada");
        Repo.BranchAtual.Should().Be("nova");
        Assunto().Should().Be("Commit de develop");
        Repo.Rodar("rev-parse", "--abbrev-ref", "@{u}").Should().Be("origin/nova", "a branch nova não acompanha a base");
        Repo.Rodar("ls-remote", "--heads", "origin", "nova").Should().Contain("refs/heads/nova");
    }

    [Fact]
    public async Task Base_local_vence_quando_nao_ha_origin_com_o_nome()
    {
        Repo.Rodar("checkout", "-b", "so-local");
        Repo.Commitar("l.txt", "l", "so local");
        Repo.Rodar("checkout", "main");

        await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("nova", "so-local"));

        Assunto().Should().Be("so local");
    }

    [Fact]
    public async Task Base_tag_funciona()
    {
        Repo.Commitar("t.txt", "t", "tag 9.1");
        Repo.Rodar("tag", "9.1");
        Repo.Commitar("u.txt", "u", "depois da tag");

        await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("h1", "9.1"));

        Assunto().Should().Be("tag 9.1");
    }

    [Fact]
    public async Task Base_vazia_parte_do_commit_atual()
    {
        await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("h3"));

        Repo.BranchAtual.Should().Be("h3");
        Assunto().Should().Be("Commit inicial");
    }

    [Fact]
    public async Task Base_inexistente_e_erro_e_nao_troca_de_branch()
    {
        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("h2", "naoexiste")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("base \"naoexiste\" não existe");
        Repo.BranchAtual.Should().Be("main");
    }

    [Fact]
    public async Task Branch_que_ja_existe_so_no_origin_pode_ser_criada_localmente()
    {
        Repo.Rodar("branch", "-D", "feature/exemplo");
        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("feature/exemplo")));

        item.Situacao.Should().Be(Situacao.Ok);
        Repo.BranchAtual.Should().Be("feature/exemplo");
        Assunto().Should().Be("Commit inicial");
    }

    [Fact]
    public async Task Force_remove_o_backup_apos_sobrescrever_com_sucesso()
    {
        var anterior = Repo.Rodar("rev-parse", "refs/heads/feature/exemplo");
        var destino = Repo.Rodar("rev-parse", "HEAD");
        var semForce = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("feature/exemplo")));
        semForce.Situacao.Should().Be(Situacao.Erro);

        var comForce = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("feature/exemplo", Forcar: true)));

        comForce.Situacao.Should().Be(Situacao.Ok);
        Dialogos.Previas.Should().ContainSingle().Which.Destrutiva.Should().BeTrue();
        Repo.BranchAtual.Should().Be("feature/exemplo");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(destino);
        Repo.Rodar("for-each-ref", "refs/heads/backup").Should().BeEmpty();
        Repo.Rodar("rev-parse", "refs/remotes/origin/feature/exemplo").Should().Be(anterior);
    }

    [Fact]
    public async Task Force_mantem_o_backup_quando_o_checkout_falha()
    {
        Repo.Rodar("checkout", "-b", "base-do-force");
        Repo.Commitar("README.md", "conteúdo da base\n", "base para o force");
        Repo.Rodar("checkout", "main");
        Escrever("README.md", "alteração local\n");
        var anterior = Repo.Rodar("rev-parse", "refs/heads/feature/exemplo");

        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("feature/exemplo", "base-do-force", Forcar: true)));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Erro!.ToString().Should().Contain("backup/branch-");
        Repo.BranchAtual.Should().Be("main");
        Repo.Rodar("rev-parse", "refs/heads/feature/exemplo").Should().Be(anterior);
        Repo.Rodar("for-each-ref", "--format=%(objectname)", "refs/heads/backup").Should().Be(anterior);
    }

    [Fact]
    public async Task Force_mantem_o_backup_quando_o_push_falha()
    {
        var anterior = Repo.Rodar("rev-parse", "refs/heads/feature/exemplo");
        var destino = Repo.Rodar("rev-parse", "HEAD");

        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("feature/exemplo", Publicar: true, Forcar: true)));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("backup/branch-");
        Repo.Rodar("rev-parse", "refs/heads/feature/exemplo").Should().Be(destino);
        Repo.Rodar("for-each-ref", "--format=%(objectname)", "refs/heads/backup").Should().Be(anterior);
    }

    [Fact]
    public async Task Force_recusa_se_a_branch_mudar_durante_a_confirmacao()
    {
        Repo.Rodar("branch", "alvo", "origin/feature/exemplo");
        var inicial = Repo.Rodar("rev-parse", "HEAD");
        Dialogos.AoConfirmar = _ => Repo.Rodar("branch", "-f", "alvo", "origin/develop");
        var atualizada = Repo.Rodar("rev-parse", "origin/develop");

        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("alvo", Forcar: true)));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "refs/heads/alvo").Should().Be(atualizada);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(inicial);
        Repo.Rodar("for-each-ref", "refs/heads/backup").Should().BeEmpty();
    }

    [Fact]
    public async Task Force_respeita_a_protecao_da_branch_alvo()
    {
        Repo.Rodar("checkout", "feature/exemplo");
        var anterior = Repo.Rodar("rev-parse", "refs/heads/main");

        var item = Unico(await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("main", Forcar: true)));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("proteção de branches");
        Repo.Rodar("rev-parse", "refs/heads/main").Should().Be(anterior);
        Dialogos.Previas.Should().BeEmpty();
    }

    [Fact]
    public async Task Nome_invalido_nao_executa_nada()
    {
        var r = await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("nome invalido..x"));

        r.EhOk.Should().BeFalse();
        r.Erro.Causa.Should().Contain("Nome de branch inválido");
        (await Consultas.NomeDeBranchValidoAsync("VENDAS-1")).Should().BeTrue();
    }

    [Fact]
    public async Task Origin_barra_nome_como_base_usa_o_remoto()
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("d.txt", "d", "so local em develop");
        Repo.Rodar("checkout", "main");

        await Operacao().ExecutarAsync(new OpcoesDeCriarBranch("nova", "origin/develop"));

        Assunto().Should().Be("Commit de develop");
    }
}
