using GitStation.Core.Armazenamento;
using GitStation.Core.Saida;

namespace GitStation.Tests.JanelaPrincipal;

/// <summary>Fetch em paralelo pela tela (coordenador + Saída), em repositórios reais em %TEMP%.</summary>
public sealed class LoteEmParaleloNaSaidaTests : IDisposable
{
    readonly List<RepositorioDescartavel> _repos = [];
    readonly ProjetosEmMemoria _projetos = new();
    readonly SaidaDeOperacoes _saida = new();
    readonly DialogosComResumoNaSaida _dialogos;
    readonly CoordenadorDeOperacoes _coordenador;

    public LoteEmParaleloNaSaidaTests()
    {
        _dialogos = new DialogosComResumoNaSaida(new DialogosFalsos(), _saida);
        _coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), _saida);
    }

    public void Dispose()
    {
        _coordenador.Dispose();
        foreach (var repo in _repos) repo.Dispose();
    }

    void CriarRepos(int quantos, string? uploadPack = null)
    {
        for (var i = 1; i <= quantos; i++)
        {
            var repo = RepositorioDescartavel.Criar();
            _repos.Add(repo);
            repo.AvancarOrigin();
            if (uploadPack is not null) repo.Rodar("config", "remote.origin.uploadpack", uploadPack);
            _projetos.Adicionar(repo.ComoProjeto($"p{i}"));
            _projetos.Marcar(repo.Caminho, true);
        }
    }

    [Fact]
    public async Task Log_do_lote_fica_agrupado_por_projeto_e_a_Saida_ao_vivo_tem_o_projeto_em_cada_linha()
    {
        CriarRepos(4);
        _saida.DetalharGit = true;
        var git = GitDeTeste.Criar(_saida);
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repos[0].Raiz), "atividades", padrao: () => []);
        using var atividade = new AtividadeDaSessao(_dialogos, arquivo: arquivo);

        var r = await _coordenador.ExecutarAsync(new FetchEmLote(_projetos, _dialogos, _coordenador, git), new OpcoesDeFetch());

        r!.Valor.Oks.Should().Be(4);
        r.Valor.Linhas.Select(l => l.Projeto).Should().Equal("p1", "p2", "p3", "p4");
        var log = atividade.Ultimo!.Log.Select(l => l.Texto).ToList();
        for (var i = 1; i <= 4; i++)
        {
            var inicio = log.IndexOf($"[{i}/4] p{i}…");
            var fim = log.FindIndex(l => l.StartsWith($"  ✓ p{i}: ", StringComparison.Ordinal));
            inicio.Should().BeGreaterThanOrEqualTo(0);
            fim.Should().BeGreaterThan(inicio + 1, "o bloco do projeto tem os comandos do git");
            log.Skip(inicio + 1).Take(fim - inicio - 1).Should().OnlyContain(l => l.StartsWith("[w]", StringComparison.Ordinal),
                "nenhuma linha de outro projeto entra no meio do bloco");
        }
        // Ao vivo, as linhas dos projetos chegam intercaladas, mas cada uma diz de qual projeto é.
        var aoVivo = _saida.Linhas.Select(l => l.Texto).TakeWhile(l => !l.StartsWith("== ", StringComparison.Ordinal)).Skip(1);
        aoVivo.Should().OnlyContain(l => l.StartsWith('[') || l.StartsWith("  ✓ p", StringComparison.Ordinal));
        _coordenador.Paralelo.Should().BeFalse("terminou");
    }

    [Fact]
    public async Task Cancelar_encerra_o_git_de_todos_os_projetos_em_andamento_e_nao_comeca_a_fila()
    {
        // O servidor demora 60 s para responder: sem encerrar os processos, o lote não terminaria no prazo.
        CriarRepos(5, uploadPack: "sleep 60; git-upload-pack");
        var execucao = _coordenador.ExecutarAsync(new FetchEmLote(_projetos, _dialogos, _coordenador, GitDeTeste.Criar()), new OpcoesDeFetch());
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (_coordenador.EmCurso.Count < 4)
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException(_coordenador.EmCurso.Count + " / " + _saida.Texto());
            await Task.Delay(20);
        }
        await Task.Delay(300); // os quatro já estão no fetch (esperando o servidor)

        var relogio = System.Diagnostics.Stopwatch.StartNew();
        _coordenador.Cancelar();
        var r = await execucao.WaitAsync(TimeSpan.FromSeconds(20));

        relogio.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(15));
        r!.Valor.Itens.Should().HaveCount(4).And.OnlyContain(i => i.Resultado.Erro == Erro.Cancelado);
        r.Valor.NaoExecutados.Should().Equal("p5");
        r.Valor.Interrompido.Should().BeTrue();
        _saida.Texto().Should().Contain("o git dos projetos em andamento será interrompido");
        _coordenador.EmAndamento.Should().BeFalse();
        _coordenador.EmCurso.Should().BeEmpty();
    }

    sealed class OperacaoParalela(IProjetos projetos, IProgresso progresso)
        : OperacaoEmLote<int, int>(projetos, new DialogosFalsos(), progresso)
    {
        public override string Id => "teste.paralelo";

        public override string Nome => "Paralelo";

        public override int Paralelismo => 4;

        protected override async Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar)
        {
            await Task.Delay(20, cancelar).ConfigureAwait(false);
            return ResultadoDoProjeto<int>.Ok(1, "feito");
        }
    }

    /// <summary>Faz o papel do Dispatcher: Post roda o aviso numa thread marcada como "da tela".</summary>
    sealed class ContextoDaTela : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => ThreadPool.QueueUserWorkItem(_ =>
        {
            SetSynchronizationContext(this);
            d(state);
        });
    }

    [Fact]
    public async Task Avisos_do_lote_em_paralelo_chegam_na_thread_da_tela()
    {
        for (var i = 1; i <= 8; i++)
        {
            _projetos.Adicionar(new($"p{i}", $@"C:\p{i}"));
            _projetos.Marcar($@"C:\p{i}", true);
        }
        var tela = new ContextoDaTela();
        var (avisos, foraDaTela) = (0, 0);
        _coordenador.Alterado += () =>
        {
            Interlocked.Increment(ref avisos);
            if (SynchronizationContext.Current != tela) Interlocked.Increment(ref foraDaTela);
        };
        var anterior = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(tela);
        Task<Resultado<ResumoDoLote<int>>?> execucao;
        try
        {
            execucao = _coordenador.ExecutarAsync(new OperacaoParalela(_projetos, _coordenador), 0);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(anterior);
        }

        (await execucao)!.Valor.Oks.Should().Be(8);
        await Task.Delay(200);
        avisos.Should().BeGreaterThan(16);
        foraDaTela.Should().Be(0, "a barra de ações e a de status mexem em objetos da tela ao receber o aviso");
    }

    [Fact]
    public void Texto_de_varias_linhas_entra_inteiro_mesmo_com_outras_threads_escrevendo()
    {
        Parallel.For(0, 8, i =>
        {
            for (var k = 0; k < 50; k++) _saida.Escrever($"[r{i}] a\n[r{i}] b\n[r{i}] c", TipoDeLinha.Fraco);
        });

        var linhas = _saida.Linhas.Select(l => l.Texto).ToList();
        linhas.Should().HaveCount(8 * 50 * 3);
        for (var j = 0; j < linhas.Count; j += 3)
        {
            var prefixo = linhas[j][..linhas[j].IndexOf(']')];
            linhas.Skip(j).Take(3).Should().Equal($"{prefixo}] a", $"{prefixo}] b", $"{prefixo}] c");
        }
    }
}
