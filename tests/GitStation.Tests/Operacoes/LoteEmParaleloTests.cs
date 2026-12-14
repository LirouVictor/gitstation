using GitStation.Core.Repos;

namespace GitStation.Tests.Operacoes;

/// <summary>Lote com vários projetos ao mesmo tempo (Fetch, Pull e Push): limite, ordem do resumo, parada e credenciais.</summary>
public sealed class LoteEmParaleloTests
{
    sealed class OperacaoParalela(
        IProjetos projetos, IProgresso progresso, int paralelismo,
        Func<Projeto, CancellationToken, Task<ResultadoDoProjeto<string>>> corpo,
        Func<Projeto, IReadOnlyList<string>>? servidores = null)
        : OperacaoEmLote<string, string>(projetos, new DialogosFalsos(), progresso)
    {
        public override string Id => "teste.paralelo";

        public override string Nome => "Paralelo";

        public override int Paralelismo => paralelismo;

        protected override Task<IReadOnlyList<string>> ServidoresAsync(Projeto projeto, string opcoes, CancellationToken cancelar) =>
            Task.FromResult(servidores?.Invoke(projeto) ?? []);

        protected override Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, string opcoes, CancellationToken cancelar) =>
            corpo(projeto, cancelar);
    }

    /// <summary>Conta quantos corpos rodam juntos e quem rodou ao lado de quem.</summary>
    sealed class Medidor
    {
        readonly object _trava = new();
        readonly HashSet<string> _rodando = [];

        public int Maximo { get; private set; }

        public List<(string Projeto, string[] Junto)> Inicios { get; } = [];

        public async Task<ResultadoDoProjeto<string>> RodarAsync(Projeto p, TimeSpan duracao, CancellationToken c, bool falhar = false)
        {
            lock (_trava)
            {
                _rodando.Add(p.Nome);
                Maximo = Math.Max(Maximo, _rodando.Count);
                Inicios.Add((p.Nome, [.. _rodando.Where(n => n != p.Nome)]));
            }
            try
            {
                await Task.Delay(duracao, c);
                return falhar ? ResultadoDoProjeto<string>.Falha(new Erro("senha recusada")) : ResultadoDoProjeto<string>.Ok(p.Nome, "feito");
            }
            finally
            {
                lock (_trava) _rodando.Remove(p.Nome);
            }
        }
    }

    readonly ProjetosEmMemoria _projetos = new();
    readonly ProgressoGravador _progresso = new();
    readonly Medidor _medidor = new();

    void CriarProjetos(int quantos)
    {
        for (var i = 1; i <= quantos; i++)
        {
            _projetos.Adicionar(new($"p{i}", $@"C:\p{i}"));
            _projetos.Marcar($@"C:\p{i}", true);
        }
    }

    [Fact]
    public async Task Roda_no_maximo_o_limite_ao_mesmo_tempo_e_o_resumo_fica_na_ordem_dos_projetos()
    {
        CriarProjetos(10);
        // Os primeiros demoram mais: terminam depois dos últimos, mas o resumo segue a ordem da grade.
        var op = new OperacaoParalela(_projetos, _progresso, 4,
            (p, c) => _medidor.RodarAsync(p, TimeSpan.FromMilliseconds(220 - (20 * int.Parse(p.Nome[1..], System.Globalization.CultureInfo.InvariantCulture))), c));

        var r = (await op.ExecutarAsync("x")).Valor;

        _medidor.Maximo.Should().Be(4);
        r.Itens.Select(i => i.Projeto.Nome).Should().Equal(Enumerable.Range(1, 10).Select(i => $"p{i}"));
        r.Linhas.Select(l => l.Projeto).Should().Equal(Enumerable.Range(1, 10).Select(i => $"p{i}"));
        r.Oks.Should().Be(10);
        r.Interrompido.Should().BeFalse();
        _progresso.Eventos.Count(e => e.Fase == FaseDoProjeto.Terminou).Should().Be(10);
    }

    [Fact]
    public async Task Erro_ou_excecao_de_um_projeto_nao_derruba_os_outros()
    {
        CriarProjetos(6);
        var op = new OperacaoParalela(_projetos, _progresso, 4, (p, c) => p.Nome switch
        {
            "p2" => throw new InvalidOperationException("quebrou"),
            "p4" => Task.FromResult(ResultadoDoProjeto<string>.Falha(new Erro("falhou"))),
            _ => _medidor.RodarAsync(p, TimeSpan.FromMilliseconds(30), c),
        });

        var r = (await op.ExecutarAsync("x")).Valor;

        (r.Oks, r.Avisos, r.Erros).Should().Be((4, 0, 2));
        r.Linhas.Select(l => l.Situacao).Should().Equal(Situacao.Ok, Situacao.Erro, Situacao.Ok, Situacao.Erro, Situacao.Ok, Situacao.Ok);
        r.CaminhosParaRetomar.Should().Equal(@"C:\p2", @"C:\p4");
        r.Interrompido.Should().BeFalse();
    }

    [Fact]
    public async Task Cancelar_interrompe_todos_os_que_rodam_e_nao_comeca_os_da_fila()
    {
        CriarProjetos(7);
        using var abortar = new CancellationTokenSource();
        using var parar = new CancellationTokenSource();
        var op = new OperacaoParalela(_projetos, _progresso, 4, (p, c) => _medidor.RodarAsync(p, Timeout.InfiniteTimeSpan, c));

        var execucao = op.ExecutarAsync("x", new SinaisDoLote(abortar.Token, parar.Token));
        await AteAsync(() => _medidor.Inicios.Count == 4);
        parar.Cancel();
        abortar.Cancel();
        var r = (await execucao.WaitAsync(TimeSpan.FromSeconds(10))).Valor;

        r.Itens.Should().HaveCount(4).And.OnlyContain(i => i.Resultado.Erro == Erro.Cancelado);
        r.Itens.Select(i => i.Projeto.Nome).Should().Equal("p1", "p2", "p3", "p4");
        r.NaoExecutados.Should().Equal("p5", "p6", "p7");
        r.Interrompido.Should().BeTrue();
        _medidor.Inicios.Should().HaveCount(4, "nenhum projeto da fila começou depois do Cancelar");
    }

    [Fact]
    public async Task Parar_deixa_os_que_rodam_terminarem_e_nao_comeca_os_da_fila()
    {
        CriarProjetos(6);
        using var parar = new CancellationTokenSource();
        var liberar = new TaskCompletionSource();
        var op = new OperacaoParalela(_projetos, _progresso, 4, async (p, c) =>
        {
            var resultado = _medidor.RodarAsync(p, TimeSpan.Zero, c);
            await liberar.Task;
            return await resultado;
        });

        var execucao = op.ExecutarAsync("x", new SinaisDoLote(CancellationToken.None, parar.Token));
        await AteAsync(() => _medidor.Inicios.Count == 4);
        parar.Cancel();
        liberar.SetResult();
        var r = (await execucao.WaitAsync(TimeSpan.FromSeconds(10))).Valor;

        r.Oks.Should().Be(4);
        r.NaoExecutados.Should().Equal("p5", "p6");
        r.Interrompido.Should().BeTrue();
    }

    [Fact]
    public async Task Primeiro_projeto_de_cada_servidor_roda_sozinho_e_depois_os_demais_vao_juntos()
    {
        CriarProjetos(8);
        // p1..p4 no github, p5..p6 no gitlab, p7..p8 sem servidor (remoto em pasta local).
        static IReadOnlyList<string> Servidor(Projeto p) => int.Parse(p.Nome[1..], System.Globalization.CultureInfo.InvariantCulture) switch
        {
            <= 4 => ["github.com"],
            <= 6 => ["gitlab.exemplo.com.br"],
            _ => [],
        };
        var op = new OperacaoParalela(_projetos, _progresso, 4, (p, c) => _medidor.RodarAsync(p, TimeSpan.FromMilliseconds(80), c), Servidor);

        var r = (await op.ExecutarAsync("x")).Valor;

        r.Oks.Should().Be(8);
        var github = _medidor.Inicios.First(i => i.Projeto is "p1" or "p2" or "p3" or "p4");
        var gitlab = _medidor.Inicios.First(i => i.Projeto is "p5" or "p6");
        // Quem abre um servidor só convive com projetos sem servidor, que nunca pedem credencial.
        github.Junto.Should().NotContain(["p1", "p2", "p3", "p4", "p5", "p6"]);
        // O github já liberado pode rodar junto do primeiro do gitlab; o primeiro do github, que ainda podia pedir senha, não.
        gitlab.Junto.Should().NotContain(github.Projeto, "dois pedidos de credencial nunca ficam abertos juntos");
        _medidor.Maximo.Should().BeGreaterThan(1, "depois de liberado, o servidor roda em paralelo");
    }

    [Fact]
    public async Task Se_o_primeiro_falha_o_proximo_do_mesmo_servidor_tambem_roda_sozinho()
    {
        CriarProjetos(4);
        var comecaram = 0;
        // Os dois primeiros a rodar têm a senha recusada.
        var op = new OperacaoParalela(_projetos, _progresso, 4,
            (p, c) => _medidor.RodarAsync(p, TimeSpan.FromMilliseconds(40), c, falhar: Interlocked.Increment(ref comecaram) <= 2),
            _ => ["github.com"]);

        var r = (await op.ExecutarAsync("x")).Valor;

        (r.Oks, r.Erros).Should().Be((2, 2));
        // A senha do primeiro foi recusada: o seguinte pode pedir de novo, então também vai sozinho (e assim até um dar certo).
        _medidor.Maximo.Should().Be(1);
    }

    [Theory]
    [InlineData("https://github.com/org/repo.git", "github.com")]
    [InlineData("https://usuario@GitLab.Exemplo.com.br/grupo/repo.git", "gitlab.exemplo.com.br")]
    [InlineData("git@github.com:org/repo.git", "github.com")]
    [InlineData("ssh://git@servidor:2222/repo.git", "servidor")]
    [InlineData(@"C:\repos\origem.git", "")]
    [InlineData("C:/repos/origem.git", "")]
    [InlineData("/c/repos/origem.git", "")]
    [InlineData(@"\\servidor\share\repo.git", "")]
    [InlineData("file:///C:/repos/origem.git", "")]
    [InlineData("../origem.git", "")]
    public void Servidor_vem_da_url_e_remoto_local_nao_tem_servidor(string url, string esperado) =>
        ServidoresDoProjeto.Host(url).Should().Be(esperado);

    static async Task AteAsync(Func<bool> condicao)
    {
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!condicao())
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException();
            await Task.Delay(10);
        }
    }
}
