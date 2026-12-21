using GitStation.Core.Estado;
using GitStation.Core.Historico;

namespace GitStation.Tests.NucleoGit;

public sealed class GitAvancadoTests : NucleoGitBase
{
    GitAvancado Operacoes => new(GitExec, Consultas, new ExploradorGit(GitExec));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Combinar_commits_preserva_a_arvore_o_restante_do_historico_e_cria_backup(bool temPosterior)
    {
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        var a = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var b = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("c.txt", "c\n", "Terceiro");
        var c = Repo.Rodar("rev-parse", "HEAD");
        if (temPosterior) Repo.Commitar("d.txt", "d\n", "Posterior");
        var head = Repo.Rodar("rev-parse", "HEAD");
        var arvore = Repo.Rodar("rev-parse", "HEAD^{tree}");
        Repo.Rodar("update-ref", "refs/remotes/origin/main", head);

        var previa = await Operacoes.PrepararCombinacaoAsync(Repo.Caminho, [c, b, a]);
        previa.EhOk.Should().BeTrue(previa.ToString());
        previa.Valor.Mensagem.Should().Be("Primeiro\n\nSegundo\n\nTerceiro");
        previa.Valor.Remotas.Should().Equal("origin/main");
        var diff = await new GitStation.Core.Diff.ServicoDiff(GitExec).ListarRevisoesAsync(Repo.Caminho, previa.Valor.Revisoes);
        diff.Valor.Select(f => f.Caminho).Should().BeEquivalentTo(new[] { "a.txt", "b.txt", "c.txt" });

        var resultado = await Operacoes.CombinarCommitsAsync(Repo.Caminho, previa.Valor, "Combinado\n\n# detalhe da mensagem", default);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        var backup = Repo.Rodar("for-each-ref", "--format=%(refname:short)", "refs/heads/backup/");
        backup.Should().MatchRegex(@"^backup/.+-combinar-\d{8}-\d{6}$");
        resultado.Valor.Texto.Should().Contain(backup);
        var combinado = temPosterior ? "HEAD^" : "HEAD";
        Repo.Rodar("log", "-1", "--format=%B", combinado).Should().Be("Combinado\n\n# detalhe da mensagem");
        Repo.Rodar("rev-parse", "HEAD^{tree}").Should().Be(arvore);
        if (temPosterior) Repo.Rodar("log", "-1", "--format=%s").Should().Be("Posterior");
        Repo.Rodar("rev-parse", "refs/remotes/origin/main").Should().Be(head);
        Repo.Rodar("for-each-ref", "--format=%(objectname)", "refs/heads/backup/").Should().Be(head);
    }

    [Fact]
    public async Task Combinar_commits_recusa_selecao_com_lacuna_e_revalida_o_repositorio()
    {
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        var a = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var b = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("c.txt", "c\n", "Terceiro");
        var c = Repo.Rodar("rev-parse", "HEAD");
        (await Operacoes.PrepararCombinacaoAsync(Repo.Caminho, [c, a])).EhOk.Should().BeFalse();
        var previa = (await Operacoes.PrepararCombinacaoAsync(Repo.Caminho, [b, a])).Valor;
        File.WriteAllText(Arquivo("b.txt"), "local");
        (await Operacoes.CombinarCommitsAsync(Repo.Caminho, previa, "Combinação", default)).EhOk.Should().BeFalse();
        Repo.Commitar("pendente.txt", "local", "Novo HEAD");
        (await Operacoes.CombinarCommitsAsync(Repo.Caminho, previa, "Combinação", default)).EhOk.Should().BeFalse();
        Repo.Rodar("for-each-ref", "--format=%(objectname)", "refs/heads/backup/").Should().BeEmpty();
    }

    [Fact]
    public async Task Combinar_commits_aceita_nao_rastreados_fora_do_intervalo_e_recusa_os_que_seriam_sobrescritos()
    {
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        var a = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("temporario.txt", "t\n", "Segundo");
        Repo.Rodar("rm", "-q", "temporario.txt");
        Repo.Rodar("commit", "-q", "-m", "Terceiro");
        var c = Repo.Rodar("rev-parse", "HEAD");
        var b = Repo.Rodar("rev-parse", "HEAD^");

        File.WriteAllText(Arquivo("temporario.txt"), "meu");
        var recusada = await Operacoes.PrepararCombinacaoAsync(Repo.Caminho, [c, b, a]);
        recusada.EhOk.Should().BeFalse();
        recusada.Erro.Causa.Should().Contain("temporario.txt");

        File.Delete(Arquivo("temporario.txt"));
        File.WriteAllText(Arquivo("anotacoes.txt"), "solto");
        var previa = await Operacoes.PrepararCombinacaoAsync(Repo.Caminho, [c, b, a]);
        previa.EhOk.Should().BeTrue(previa.ToString());
        (await Operacoes.CombinarCommitsAsync(Repo.Caminho, previa.Valor, "Combinado", default)).EhOk.Should().BeTrue();
        File.ReadAllText(Arquivo("anotacoes.txt")).Should().Be("solto");
        Repo.Rodar("log", "-1", "--format=%s").Should().Be("Combinado");
    }

    [Fact]
    public async Task Rebase_interativo_aplica_ordem_e_drop_do_plano()
    {
        Repo.Rodar("checkout", "-b", "feature/editar");
        var baseDoRebase = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        Repo.Commitar("c.txt", "c\n", "Terceiro");
        var operacoes = Operacoes;
        var recentes = await operacoes.PrimeirosCommitsDoRebaseAsync(Repo.Caminho);
        recentes.Take(3).Select(c => c.Assunto).Should().Equal("Terceiro", "Segundo", "Primeiro");
        (await operacoes.PlanejarRebaseAsync(Repo.Caminho, recentes[1].Hash + "^")).Valor.Commits
            .Select(c => c.Assunto).Should().Equal("Segundo", "Terceiro");
        var plano = (await operacoes.PlanejarRebaseAsync(Repo.Caminho, baseDoRebase)).Valor;
        var (a, b, c) = (plano.Commits[0], plano.Commits[1], plano.Commits[2]);
        GitAvancado.InterpretarPlano($"exec {a.Hash}", plano).EhOk.Should().BeFalse();
        GitAvancado.InterpretarPlano($"fixup {a.Hash}\npick {b.Hash}\npick {c.Hash}", plano).EhOk.Should().BeFalse();

        var resultado = await operacoes.RebaseInterativoAsync(Repo.Caminho, plano, $"pick {c.Hash}\ndrop {b.Hash}\npick {a.Hash}", default);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        Repo.Rodar("log", "-2", "--format=%s").Should().Be("Primeiro\nTerceiro");
        File.Exists(Arquivo("b.txt")).Should().BeFalse();
        Repo.BranchAtual.Should().Be("feature/editar");
    }

    [Fact]
    public async Task Bisect_marca_revisao_e_fecha_voltando_para_a_branch()
    {
        var bom = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("a.txt", "a\n", "Ainda bom");
        Repo.Commitar("b.txt", "b\n", "Primeiro ruim");
        Repo.Commitar("c.txt", "c\n", "Ruim");
        var ruim = Repo.Rodar("rev-parse", "HEAD");
        var operacoes = Operacoes;

        (await operacoes.BisectAsync(Repo.Caminho, PassoDoBisect.Iniciar, bom, ruim, default)).EhOk.Should().BeTrue();
        (await operacoes.BisectAtivoAsync(Repo.Caminho)).Should().BeTrue();
        var emTeste = (await operacoes.LerBisectAsync(Repo.Caminho)).Valor!;
        emTeste.Candidatos.Should().Be(3);
        emTeste.PrimeiroRuim.Should().BeNull();
        (await operacoes.BisectAsync(Repo.Caminho, PassoDoBisect.Bom, "", "", default, bom)).EhOk.Should().BeFalse();
        Repo.BranchAtual.Should().Be("HEAD");
        for (var i = 0; i < 2 && Repo.Rodar("rev-parse", "--verify", "refs/bisect/bad") != Repo.Rodar("rev-parse", "HEAD"); i++)
        {
            var passo = File.Exists(Arquivo("b.txt")) ? PassoDoBisect.Ruim : PassoDoBisect.Bom;
            (await operacoes.BisectAsync(Repo.Caminho, passo, "", "", default)).EhOk.Should().BeTrue();
        }
        Repo.Rodar("show", "-s", "--format=%s", "refs/bisect/bad").Should().Be("Primeiro ruim");
        var encontrado = (await operacoes.LerBisectAsync(Repo.Caminho)).Valor!;
        encontrado.PrimeiroRuim.Should().Be(Repo.Rodar("rev-parse", "refs/bisect/bad"));
        encontrado.Assunto.Should().Be("Primeiro ruim");
        (await operacoes.BisectAsync(Repo.Caminho, PassoDoBisect.Encerrar, "", "", default)).EhOk.Should().BeTrue();
        Repo.BranchAtual.Should().Be("main");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(ruim);
    }

    [Fact]
    public async Task Worktrees_lista_e_remove_apenas_worktree_limpa()
    {
        var pasta = Path.Combine(Repo.Raiz, "outra revisão");
        var operacoes = Operacoes;
        var criar = await operacoes.AdicionarWorktreeAsync(Repo.Caminho, pasta, "HEAD", "feature/worktree", default);
        criar.EhOk.Should().BeTrue(criar.ToString());
        var lista = (await operacoes.WorktreesAsync(Repo.Caminho)).Valor;
        lista.Should().ContainSingle(w => w.Principal);
        lista.Should().Contain(w => w.Branch == "feature/worktree" && !w.Principal);
        Repo.BranchAtual.Should().Be("main");
        var caminhoGit = lista.Single(w => !w.Principal).Caminho;
        var selecaoAntiga = lista.Single(w => !w.Principal) with { Hash = "sha-anterior" };
        (await operacoes.RemoverWorktreeAsync(Repo.Caminho, selecaoAntiga, default)).EhOk.Should().BeFalse();
        (await operacoes.BloquearWorktreeAsync(Repo.Caminho, caminhoGit, true, default)).EhOk.Should().BeTrue();
        (await operacoes.RemoverWorktreeAsync(Repo.Caminho, pasta, default)).EhOk.Should().BeFalse();
        (await operacoes.BloquearWorktreeAsync(Repo.Caminho, caminhoGit, false, default)).EhOk.Should().BeTrue();
        var arquivo = Path.Combine(pasta, "pendente.txt");
        File.WriteAllText(arquivo, "não perca");
        (await operacoes.RemoverWorktreeAsync(Repo.Caminho, pasta, default)).EhOk.Should().BeFalse();
        (await operacoes.RemoverWorktreeAsync(Repo.Caminho, Repo.Caminho, default)).EhOk.Should().BeFalse();
        File.ReadAllText(arquivo).Should().Be("não perca");
        File.Delete(arquivo);
        (await operacoes.RemoverWorktreeAsync(Repo.Caminho, pasta, default)).EhOk.Should().BeTrue();
        (await operacoes.WorktreesAsync(Repo.Caminho)).Valor.Should().ContainSingle();
    }

    [Fact]
    public async Task Versao_le_a_revisao_atual_e_aceita_xml_json_e_texto()
    {
        Repo.Commitar("pom.xml", "<project xmlns=\"http://maven.apache.org/POM/4.0.0\"><properties><framework.version>5.055-1</framework.version></properties></project>", "POM");
        Repo.Commitar("package.json", "{\"version\":\"2.4.0\"}", "JSON");
        Repo.Commitar("VERSION", "1.2.3\n", "Texto");
        Escrever("VERSION", "mudança local\n");
        var leitor = new LeitorDeSituacao(new LeitorDeEstado(GitExec), GitExec);
        var casos = new[] { new FonteDaVersao("pom.xml", "properties/framework.version"), new("package.json", "version"), new("VERSION"), new("../VERSION") };
        var lidos = await leitor.LerTodosAsync(casos.Select(f => Projeto with { FonteDaVersao = f }).ToArray());
        lidos.Select(l => l.Versao).Should().Equal("5.055-1", "2.4.0", "1.2.3", "");
    }

    [Fact]
    public void Grafo_preserva_colunas_e_conexoes_ao_filtrar_historico_divergente()
    {
        var ramos = Enumerable.Range(0, 12).Select(i => $"ramo{i}").ToArray();
        var commits = new[] { Linha("merge", true, ramos) }
            .Concat(ramos.Select(ramo => Linha(ramo, false, "raiz")))
            .Append(Linha("raiz", false)).ToArray();

        Conferir(commits, ramos.Length, false);
        Conferir(commits.Where(c => c.Hash != ramos[5]).ToArray(), ramos.Length - 1, true);

        static CommitLinha Linha(string hash, bool merge, params string[] pais) =>
            new(hash, "", "", "", "", DateTime.UnixEpoch, merge, pais);

        static void Conferir(CommitLinha[] linhas, int ramosVisiveis, bool filtrado)
        {
            var esperado = new List<LinhaDoGrafo>
            {
                new(0, false, [], Enumerable.Range(0, ramosVisiveis).ToArray(), filtrado, true),
                new(0, true, Enumerable.Range(1, ramosVisiveis - 1).Select(i => new LigacaoDoGrafo(i, i)).ToArray(),
                    [0], false, false),
            };
            for (int trilhas = ramosVisiveis; trilhas >= 2; trilhas--)
            {
                var continuacoes = new[] { new LigacaoDoGrafo(0, 0) }
                    .Concat(Enumerable.Range(2, trilhas - 2).Select(i => new LigacaoDoGrafo(i, i - 1))).ToArray();
                esperado.Add(new(1, true, continuacoes, [0], false, false));
            }
            esperado.Add(new(0, true, [], [], false, false));

            GrafoDeCommits.Montar(linhas).Should().BeEquivalentTo(esperado, opcoes => opcoes.WithStrictOrdering());
        }
    }

    [Fact]
    public async Task Grafo_liga_merge_aos_dois_pais_e_indica_pais_filtrados()
    {
        Repo.Rodar("checkout", "-b", "feature/ramos");
        Repo.Commitar("feature.txt", "feature\n", "Feature");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("main.txt", "main\n", "Main");
        Repo.Rodar("merge", "--no-ff", "feature/ramos", "-m", "Merge");
        var linhas = (await new LeitorDeHistorico(GitExec).LerAsync(Repo.Caminho, "HEAD")).Valor;
        var grafo = GrafoDeCommits.Montar(linhas);
        grafo[0].Merge.Should().BeTrue();
        grafo[0].Pais.Should().Equal(0, 1);
        grafo.Skip(1).Should().Contain(l => l.TemEntrada && l.Continuacoes.Count > 0);
        GrafoDeCommits.Montar([linhas[0]])[0].PaisOcultos.Should().BeTrue();
    }
}
