using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitStation.Tests.Operacoes;

public sealed class DecoradoresTests : IDisposable
{
    sealed class OperacaoSimples(
        IProjetos projetos, bool destrutiva = false)
        : OperacaoEmLote<int, int>(projetos, new DialogosFalsos(), new ProgressoNulo())
    {
        public int Execucoes { get; private set; }

        public override string Id => "teste.simples";

        public override string Nome => "Simples";

        public override bool Destrutiva => destrutiva;

        protected override Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar)
        {
            Execucoes++;
            return Task.FromResult(ResultadoDoProjeto<int>.Ok(opcoes));
        }
    }

    sealed class LogEspiao : ILogger<ExecutorComLog>
    {
        public List<string> Mensagens { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensagens.Add($"{logLevel}: {formatter(state, exception)}");
    }

    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly ProjetosEmMemoria _projetos = new();

    public DecoradoresTests()
    {
        _projetos.Adicionar(_repo.ComoProjeto());
        _projetos.Marcar(_repo.Caminho, true);
    }

    public void Dispose() => _repo.Dispose();

    static GitExecutor CriarGit() => GitDeTeste.Criar();

    [Fact]
    public async Task Operacao_destrutiva_em_branch_protegida_e_bloqueada()
    {
        var op = new OperacaoSimples(_projetos, destrutiva: true);
        var executor = new ExecutorComProtecao(new ExecutorDeOperacoes(), CriarGit(), RegrasDeProtecao.Padrao);

        var r = await executor.ExecutarAsync(op, 1); // o repositório está na main

        r.Erro.Causa.Should().Be("'Simples' bloqueada pela proteção de branches");
        r.Erro.Explicacao.Should().Contain("projeto-teste (main)");
        op.Execucoes.Should().Be(0);
    }

    // Responde o rev-parse com a branch de cada caminho, demorando mais nos primeiros, e conta quantos rodam juntos.
    sealed class GitDeBranches(IReadOnlyDictionary<string, (string Branch, int Demora)> porCaminho) : IGit
    {
        int _emAndamento;

        public int MaximoAoMesmoTempo { get; private set; }

        public async Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            var agora = Interlocked.Increment(ref _emAndamento);
            lock (porCaminho) MaximoAoMesmoTempo = Math.Max(MaximoAoMesmoTempo, agora);
            var (branch, demora) = porCaminho[args.Repositorio];
            await Task.Delay(demora, cancelar);
            Interlocked.Decrement(ref _emAndamento);
            return new SaidaProcesso(0, System.Text.Encoding.UTF8.GetBytes(branch + "\n"), [], TimeSpan.Zero);
        }

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) =>
            Resultado.Ok(await ExecutarBrutoAsync(args, cancelar));
    }

    [Fact]
    public async Task Protecao_consulta_os_projetos_em_paralelo_e_lista_na_ordem_dos_projetos()
    {
        var projetos = new ProjetosEmMemoria();
        var git = new GitDeBranches(new Dictionary<string, (string, int)>
        {
            [@"C:\p\c"] = ("main", 300),
            [@"C:\p\a"] = ("feature/x", 200),
            [@"C:\p\b"] = ("release-1", 100),
            [@"C:\p\d"] = ("develop", 10),
        });
        foreach (var nome in new[] { "c", "a", "b", "d" })
        {
            projetos.Adicionar(new Projeto(nome, $@"C:\p\{nome}"));
            projetos.Marcar($@"C:\p\{nome}", true);
        }

        var regras = new RegrasDeProtecao(["main", "release*", "develop"]);
        var op = new OperacaoSimples(projetos, destrutiva: true);
        var r = await new ExecutorComProtecao(new ExecutorDeOperacoes(), git, regras).ExecutarAsync(op, 1);

        r.Erro.Explicacao.Should().Contain("c (main), b (release-1), d (develop)");
        git.MaximoAoMesmoTempo.Should().BeGreaterThan(1);
        op.Execucoes.Should().Be(0);
    }

    [Fact]
    public async Task Operacao_destrutiva_em_branch_livre_executa()
    {
        _repo.Rodar("checkout", "feature/exemplo");
        var op = new OperacaoSimples(_projetos, destrutiva: true);
        var executor = new ExecutorComProtecao(new ExecutorDeOperacoes(), CriarGit(), RegrasDeProtecao.Padrao);

        (await executor.ExecutarAsync(op, 1)).EhOk.Should().BeTrue();
        op.Execucoes.Should().Be(1);
    }

    [Fact]
    public async Task Operacao_que_nao_e_destrutiva_ignora_a_protecao()
    {
        var op = new OperacaoSimples(_projetos, destrutiva: false);
        var executor = new ExecutorComProtecao(new ExecutorDeOperacoes(), CriarGit(), RegrasDeProtecao.Padrao);

        (await executor.ExecutarAsync(op, 1)).EhOk.Should().BeTrue();
    }

    [Fact]
    public async Task Log_registra_inicio_e_fim_com_contagens_e_o_motivo_da_recusa()
    {
        var log = new LogEspiao();
        var op = new OperacaoSimples(_projetos);
        var executor = new ExecutorComLog(new ExecutorDeOperacoes(), log);

        await executor.ExecutarAsync(op, 1);
        await new ExecutorComLog(new ExecutorComProtecao(new ExecutorDeOperacoes(), CriarGit(), RegrasDeProtecao.Padrao),
            log).ExecutarAsync(new OperacaoSimples(_projetos, destrutiva: true), 1); // recusada: o repositório está na main

        log.Mensagens.Should().Contain(m => m.Contains("teste.simples iniciada"))
            .And.Contain(m => m.Contains("1 ok, 0 aviso(s), 0 erro(s)"))
            .And.Contain(m => m.StartsWith("Warning") && m.Contains("não executada"));
    }

    [Fact]
    public async Task Cadeia_montada_por_DI_aplica_a_protecao()
    {
        var servicos = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton<IProjetos>(_projetos)
            .AddGitStationCore(new PastaDeDados(Path.Combine(_repo.Raiz, "dados")));
        using var sp = servicos.BuildServiceProvider();
        var executor = sp.GetRequiredService<IExecutorDeOperacoes>();

        (await executor.ExecutarAsync(new OperacaoSimples(_projetos, destrutiva: true), 1)).Erro.Causa.Should().Contain("proteção de branches");
        (await executor.ExecutarAsync(new OperacaoSimples(_projetos), 1)).EhOk.Should().BeTrue();
    }
}
