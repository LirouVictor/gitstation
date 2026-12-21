using System.Collections.Concurrent;
using GitStation.Core.Estado;

namespace GitStation.Tests.NucleoGit;

/// <summary>C2: a leitura do estado de cada projeto deve gastar poucos processos git (cada um custa dezenas de ms no Windows).</summary>
public sealed class LeituraDeEstadoRapidaTests : NucleoGitBase
{
    sealed class GitContador(IGit interno) : IGit
    {
        public int Chamadas { get; private set; }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Chamadas++;
            return interno.ExecutarBrutoAsync(args, cancelar);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Chamadas++;
            return interno.ExecutarAsync(args, cancelar);
        }
    }

    [Fact]
    public async Task Ler_um_projeto_usa_um_unico_processo_git()
    {
        var contador = new GitContador(GitExec);
        var leitor = new LeitorDeEstado(contador);

        var estado = await leitor.LerAsync(Projeto);

        estado.Branch.Should().Be("main");
        estado.TemUpstream.Should().BeTrue();
        contador.Chamadas.Should().Be(1);
    }

    [Fact]
    public async Task Detecta_rebase_e_merge_em_andamento_sem_processo_extra()
    {
        Repo.Rodar("checkout", "-b", "feat");
        Repo.Commitar("README.md", "feat\n", "feat");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("README.md", "main\n", "main");
        var merge = await GitExec.ExecutarBrutoAsync(Git.Em(Repo.Caminho).Comando("merge").Argumento("feat"));
        merge.Sucesso.Should().BeFalse();
        var contador = new GitContador(GitExec);

        var estado = await new LeitorDeEstado(contador).LerAsync(Projeto);

        estado.Operacao.Should().Be("merge em andamento");
        contador.Chamadas.Should().Be(1);
    }

    /// <summary>Status de cada pasta (com <c>.git</c> vazio) sem processo; o da última só sai quando o teste libera.</summary>
    sealed class GitComUmLento(string lento) : IGit
    {
        readonly TaskCompletionSource _liberar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int _simultaneos, _maximo;

        public ConcurrentQueue<string> VersoesLidas { get; } = new();
        public int MaximoSimultaneo => _maximo;

        public void Liberar() => _liberar.TrySetResult();

        public async Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            var agora = Interlocked.Increment(ref _simultaneos);
            int anterior;
            while ((anterior = Volatile.Read(ref _maximo)) < agora && Interlocked.CompareExchange(ref _maximo, agora, anterior) != anterior) { }
            try
            {
                await Task.Delay(5, cancelar);
                if (args.Argumentos.Contains("cat-file"))
                {
                    if (args.Argumentos.Contains("-s")) return new(0, "6\n"u8.ToArray(), [], TimeSpan.Zero);
                    VersoesLidas.Enqueue(args.Repositorio);
                    return new(0, "1.2.3\n"u8.ToArray(), [], TimeSpan.Zero);
                }
                if (args.Repositorio == lento) await _liberar.Task.WaitAsync(cancelar);
                return new(0, "# branch.oid 0123456789abcdef\n# branch.head main\n"u8.ToArray(), [], TimeSpan.Zero);
            }
            finally { Interlocked.Decrement(ref _simultaneos); }
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) =>
            throw new NotSupportedException();
    }

    static Projeto[] PastasComGit(DirectoryInfo pasta, int quantidade) => [.. Enumerable.Range(0, quantidade).Select(i =>
    {
        var caminho = Path.Combine(pasta.FullName, $"p{i:00}");
        Directory.CreateDirectory(Path.Combine(caminho, ".git"));
        return new Projeto($"p{i:00}", caminho) { FonteDaVersao = new("versao.txt") };
    })];

    [Fact]
    public async Task Versao_de_um_projeto_ja_lido_nao_espera_o_status_do_mais_lento_e_o_paralelismo_continua_6()
    {
        var pasta = Directory.CreateTempSubdirectory("gs-leitura-lenta-");
        try
        {
            var projetos = PastasComGit(pasta, 13);
            var git = new GitComUmLento(projetos[^1].Caminho);

            var leitura = new LeitorDeSituacao(new LeitorDeEstado(git), git).LerTodosAsync(projetos);
            for (var i = 0; i < 300 && git.VersoesLidas.IsEmpty; i++) await Task.Delay(10);
            git.VersoesLidas.Should().NotBeEmpty("o projeto já lido segue para a versão sem esperar o status do mais lento");
            leitura.IsCompleted.Should().BeFalse();

            git.Liberar();
            var lidos = await leitura;
            lidos.Select(s => s.Projeto).Should().Equal(projetos, "o resultado continua na ordem recebida");
            lidos.Should().OnlyContain(s => s.Versao == "1.2.3" && s.Estado.Branch == "main");
            git.MaximoSimultaneo.Should().BeLessThanOrEqualTo(6, "a leitura não abre mais processos git que antes");
        }
        finally { pasta.Delete(recursive: true); }
    }

    sealed class Avisos : IProgress<SituacaoDoProjeto>
    {
        public ConcurrentQueue<SituacaoDoProjeto> Recebidos { get; } = new();

        public void Report(SituacaoDoProjeto value) => Recebidos.Enqueue(value);
    }

    [Fact]
    public async Task Avisa_cada_projeto_assim_que_termina_e_nao_avisa_o_cancelado()
    {
        var pasta = Directory.CreateTempSubdirectory("gs-leitura-avisos-");
        try
        {
            var projetos = PastasComGit(pasta, 13);
            var git = new GitComUmLento(projetos[0].Caminho);
            var avisos = new Avisos();

            var leitura = new LeitorDeSituacao(new LeitorDeEstado(git), git).LerTodosAsync(projetos, new Dictionary<string, SituacaoDoProjeto>(), avisos);
            for (var i = 0; i < 300 && avisos.Recebidos.Count < 12; i++) await Task.Delay(10);
            avisos.Recebidos.Select(s => s.Projeto).Should().BeEquivalentTo(projetos[1..], "o primeiro da lista é o lento e não segura os outros");
            git.Liberar();
            var lidos = await leitura;
            avisos.Recebidos.Should().HaveCount(13).And.Contain(lidos, "cada projeto é avisado uma vez, com o mesmo objeto do resultado");
            lidos.Select(s => s.Projeto).Should().Equal(projetos);

            var lento = new GitComUmLento(projetos[0].Caminho);
            var cancelados = new Avisos();
            using var cancelar = new CancellationTokenSource();
            var interrompida = new LeitorDeSituacao(new LeitorDeEstado(lento), lento)
                .LerTodosAsync(projetos, new Dictionary<string, SituacaoDoProjeto>(), cancelados, cancelar.Token);
            for (var i = 0; i < 300 && cancelados.Recebidos.Count < 12; i++) await Task.Delay(10);
            cancelar.Cancel();
            await FluentActions.Awaiting(() => interrompida).Should().ThrowAsync<OperationCanceledException>();
            cancelados.Recebidos.Should().HaveCount(12).And.NotContain(s => s.Projeto == projetos[0]);
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public void Interpreta_o_status_porcelain_v2()
    {
        const string saida = "# branch.oid 1234567890abcdef\n# branch.head feature/x\n# branch.upstream origin/feature/x\n# branch.ab +2 -3\n"
            + "1 .M N... 100644 100644 100644 a b README.md\n2 R. N... 100644 100644 100644 a b R100 novo.txt\torig.txt\nu UU N... 1 2 3 4 a b c f.txt\n? x.txt\n? y/\n! ignorado.log\n";

        var s = StatusPorcelainV2.Interpretar(saida);

        (s.Branch, s.Detached, s.Head, s.TemUpstream, s.Ahead, s.Behind).Should().Be(("feature/x", false, "", true, 2, 3));
        (s.Alteracoes, s.NaoVersionados).Should().Be((3, 2));
    }

    [Fact]
    public void Detached_e_upstream_sumido_nao_tem_ab()
    {
        var s = StatusPorcelainV2.Interpretar("# branch.oid abcdef1234567890\n# branch.head (detached)\n");
        (s.Detached, s.Branch, s.Head, s.TemUpstream).Should().Be((true, "", "abcdef1", false));

        var sumido = StatusPorcelainV2.Interpretar("# branch.oid abc\n# branch.head main\n# branch.upstream origin/main\n");
        (sumido.TemUpstream, sumido.Ahead, sumido.Behind).Should().Be((false, 0, 0));
    }
}
