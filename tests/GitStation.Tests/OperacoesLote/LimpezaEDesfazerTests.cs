using GitStation.Core.Operacoes.DesfazerCommit;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Excluir;
using GitStation.Core.Operacoes.Limpeza;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Estado;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class LimpezaEDesfazerTests : NucleoGitBase
{
    LimpezaEmLote Limpeza() =>
        new(Projetos, Dialogos, Progresso, GitExec, Consultas, new ExclusorDeRefs(GitExec, Consultas, RegrasDeProtecao.Padrao), RegrasDeProtecao.Padrao);

    DesfazerCommitEmLote Desfazer() => new(Projetos, Dialogos, Progresso, GitExec, Consultas);


    string[] Branches() => Repo.Rodar("branch", "--format=%(refname:short)").Split('\n');

    void MesclarNaMain(string branch)
    {
        Repo.Rodar("checkout", "-b", branch);
        Repo.Commitar(branch.Replace('/', '-') + ".txt", "x\n", "trabalho de " + branch);
        Repo.Rodar("checkout", "main");
        Repo.Rodar("merge", "--no-ff", "-m", "merge " + branch, branch);
        Repo.Rodar("push", "origin", "main");
    }

    [Fact]
    public async Task Limpeza_lista_so_as_mescladas_e_ignora_protegidas_e_nao_mescladas()
    {
        MesclarNaMain("feat/done");

        var previa = await Limpeza().ListarAsync([Projeto], new OpcoesDeLimpeza());

        var item = previa.Itens.Should().ContainSingle().Subject;
        item.Alvo.Nome.Should().Be("feat/done");
        item.MarcarPadrao.Should().BeTrue();
        item.Alvo.DispensaBackup.Should().BeTrue();
    }

    [Fact]
    public async Task Limpeza_exclui_so_as_marcadas_e_mescladas_dispensam_backup()
    {
        MesclarNaMain("feat/done");
        MesclarNaMain("feat/outra");
        var opcoes = new OpcoesDeLimpeza();
        var previa = await Limpeza().ListarAsync([Projeto], opcoes);
        var marcada = previa.Itens.Single(i => i.Alvo.Nome == "feat/done").Chave;

        var item = Unico(await Limpeza().ExecutarAsync(opcoes with { Selecionadas = [marcada] }));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Branches().Should().NotContain("feat/done").And.Contain("feat/outra");
        Branches().Should().NotContain(b => b.StartsWith("backup/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Limpeza_no_origin_so_envia_o_backup_com_a_opcao(bool enviar)
    {
        var opcoes = new OpcoesDeLimpeza(Mescladas: false, Inativas: true, Dias: 0, Local: false, Remoto: true) { EnviarBackup = enviar };
        var operacao = new LimpezaEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas,
            new ExclusorDeRefs(GitExec, Consultas, new RegrasDeProtecao([])), new RegrasDeProtecao([]));
        var previa = await operacao.ListarAsync([Projeto], opcoes);
        var item = previa.Itens.Single(i => i.Alvo.Nome == "feature/exemplo");
        item.Alvo.DispensaBackup.Should().BeFalse("não tem merge: precisa de backup");

        var resultado = Unico(await operacao.ExecutarAsync(opcoes with { Selecionadas = [item.Chave] }));

        resultado.Situacao.Should().Be(Situacao.Ok, resultado.Mensagem);
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/exemplo").Should().BeEmpty();
        Branches().Should().Contain(b => b.StartsWith("backup/feature-exemplo-", StringComparison.Ordinal));
        var noOrigin = Repo.Rodar("ls-remote", "--heads", "origin", "backup/*");
        if (enviar) noOrigin.Should().NotBeEmpty();
        else noOrigin.Should().BeEmpty();
    }

    [Fact]
    public async Task Limpeza_sem_selecao_e_recusada()
    {
        var resultado = await Limpeza().ExecutarAsync(new OpcoesDeLimpeza(Selecionadas: []));

        resultado.EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Limpeza_preserva_branch_cuja_ponta_mudou_depois_da_previa()
    {
        MesclarNaMain("feat/done");
        var opcoes = new OpcoesDeLimpeza();
        var operacao = Limpeza();
        var previa = await operacao.ListarAsync([Projeto], opcoes);
        var item = previa.Itens.Should().ContainSingle().Which;
        var novaPonta = Repo.Rodar("rev-parse", "main");
        Repo.Rodar("branch", "-f", "feat/done", novaPonta);

        var resultado = Unico(await operacao.ExecutarAsync(opcoes with { Selecionadas = [item.Chave], Previa = previa.Itens }));

        resultado.Situacao.Should().Be(Situacao.Erro);
        resultado.Mensagem.Should().Contain("mudou depois da prévia");
        Repo.Rodar("rev-parse", "refs/heads/feat/done").Should().Be(novaPonta);
    }

    [Fact]
    public async Task Desfazer_volta_um_commit_mantendo_as_alteracoes_na_staging()
    {
        Repo.Rodar("checkout", "-b", "feat/d");
        Repo.Commitar("d.txt", "d\n", "feat: d");

        var item = Unico(await Desfazer().ExecutarAsync(new OpcoesDeDesfazer()));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("status", "--porcelain").Should().Contain("A  d.txt");
    }

    [Fact]
    public async Task Desfazer_nao_mexe_em_commit_ja_enviado_sem_permissao()
    {
        Repo.Rodar("checkout", "-b", "feat/e");
        Repo.Commitar("e.txt", "e\n", "feat: e");
        Repo.Rodar("push", "-u", "origin", "feat/e");
        var antes = Repo.Rodar("rev-parse", "HEAD");

        var negado = Unico(await Desfazer().ExecutarAsync(new OpcoesDeDesfazer()));
        negado.Situacao.Should().Be(Situacao.Aviso);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(antes);

        var permitido = Unico(await Desfazer().ExecutarAsync(new OpcoesDeDesfazer(EnviadosPermitidos: new HashSet<string> { Projeto.Caminho })));
        permitido.Mensagem.Should().Contain("force");
        Repo.Rodar("rev-parse", "HEAD").Should().NotBe(antes);
    }

    [Fact]
    public async Task Desfazer_ignora_se_o_head_mudou_depois_da_previa()
    {
        Repo.Rodar("checkout", "-b", "feat/f");
        Repo.Commitar("f.txt", "f\n", "feat: f");
        var antes = Repo.Rodar("rev-parse", "HEAD");

        var item = Unico(await Desfazer().ExecutarAsync(new OpcoesDeDesfazer(Esperados: new Dictionary<string, string> { [Projeto.Caminho] = "0000000" })));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(antes);
    }



    /// <summary>
    /// Duas branches com o upstream apagado no origin (uma já mesclada na main, outra com commit só nela), um backup antigo,
    /// um recente e a main como branch atual.
    /// </summary>
    void MontarSobras()
    {
        Repo.CriarBranch("feat/no-pr");
        Repo.Rodar("checkout", "main");
        Repo.Rodar("merge", "--no-ff", "-m", "merge feat/no-pr", "feat/no-pr");
        Repo.CriarBranch("feat/so-local");
        Repo.Rodar("checkout", "main");
        Repo.Rodar("push", "origin", "--delete", "feat/no-pr", "feat/so-local");
        Repo.Rodar("fetch", "--prune", "origin");
        Repo.Rodar("branch", "backup/reset-20250101-101010-abcd1234", "main");
        Repo.Rodar("branch", $"backup/reset-{DateTime.Now:yyyyMMdd-HHmmss}-novo", "main");
    }

    [Fact]
    public void Lateral_conta_upstream_apagado_e_backup_antigo_pela_pasta_git()
    {
        MontarSobras();

        BranchesParaLimpar.Contar(Repo.Caminho, DateTimeOffset.Now).Should().Be(new BranchesSobrando(UpstreamSumiu: 2, BackupsAntigos: 1));
        BranchesParaLimpar.Contar(Repo.Caminho, DateTimeOffset.Now, b => b == "feat/so-local")!.UpstreamSumiu.Should().Be(1, "protegida não conta");
        Repo.Rodar("checkout", "feat/no-pr");
        BranchesParaLimpar.Contar(Repo.Caminho, DateTimeOffset.Now)!.UpstreamSumiu.Should().Be(1, "a branch atual nunca conta");
        Repo.Rodar("pack-refs", "--all");
        BranchesParaLimpar.Contar(Repo.Caminho, DateTimeOffset.Now)!.Total.Should().Be(2, "refs empacotadas também contam");
    }

    [Fact]
    public async Task Limpeza_de_sobras_desmarca_quem_tem_commit_so_nela_e_nao_faz_backup_de_backup()
    {
        MontarSobras();

        var previa = await Limpeza().ListarAsync([Projeto], new OpcoesDeLimpeza(Mescladas: false) { UpstreamSumiu = true, BackupsAntigos = true });

        previa.Itens.Select(i => i.Alvo.Nome).Should().BeEquivalentTo("feat/no-pr", "feat/so-local", "backup/reset-20250101-101010-abcd1234");
        var soLocal = previa.Itens.Single(i => i.Alvo.Nome == "feat/so-local");
        soLocal.MarcarPadrao.Should().BeFalse();
        soLocal.Motivo.Should().Contain("só existem nela");
        previa.Itens.Single(i => i.Alvo.Nome == "feat/no-pr").MarcarPadrao.Should().BeTrue();
        var backup = previa.Itens.Single(i => i.Alvo.Nome.StartsWith("backup/", StringComparison.Ordinal));
        (backup.MarcarPadrao, backup.Alvo.DispensaBackup, backup.Alvo.ExcluirRemoto).Should().Be((true, true, false));

        var opcoes = new OpcoesDeLimpeza(Mescladas: false) { UpstreamSumiu = true, BackupsAntigos = true, Alvo = [Projeto] };
        var item = Unico(await Limpeza().ExecutarAsync(opcoes with { Selecionadas = [.. previa.Itens.Where(i => i.MarcarPadrao).Select(i => i.Chave)] }));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Branches().Should().Contain("feat/so-local").And.NotContain("feat/no-pr").And.NotContain("backup/reset-20250101-101010-abcd1234");
        Branches().Count(b => b.StartsWith("backup/", StringComparison.Ordinal)).Should().Be(2, "o recente fica e a feat/no-pr ganha backup local");
        Repo.Rodar("ls-remote", "--heads", "origin").Should().NotContain("backup/");
    }
}
