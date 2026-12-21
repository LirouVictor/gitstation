using System.Globalization;
using System.Text;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    [Theory]
    [InlineData(299, new[] { 299 }, new[] { 299 })]
    [InlineData(300, new[] { 300 }, new[] { 300 })]
    [InlineData(301, new[] { 300, 301 }, new[] { 301 })]
    [InlineData(600, new[] { 300, 600 }, new[] { 301, 299 })]
    [InlineData(601, new[] { 300, 600, 601 }, new[] { 301, 300 })]
    public void Paginacao_publica_prefixos_e_para_no_fim(int total, int[] paginas, int[] registros)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, total);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var todos = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            todos.Should().HaveCount(total);

            await painel.CarregarAsync("volume", merges: true);
            for (var i = 0; i < paginas.Length; i++)
            {
                ConferirTrecho(painel, todos.Take(paginas[i]).ToArray());
                painel.PodeCarregarMais.Should().Be(i + 1 < paginas.Length);
                await painel.CarregarMaisAsync();
            }

            git.RegistrosPorPagina.Should().Equal(registros);
        });
    }

    [Fact]
    public void Paginacao_le_os_metadados_de_cada_commit_uma_vez_ao_percorrer_3000_commits()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 3000);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            await painel.CarregarAsync("volume", merges: true);
            for (var i = 1; i < 10; i++)
            {
                painel.PodeCarregarMais.Should().BeTrue();
                await painel.CarregarMaisAsync();
            }

            painel.PodeCarregarMais.Should().BeFalse();
            var todos = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            ConferirTrecho(painel, todos);
            git.RegistrosPorPagina.Should().Equal(301, 1199, 1200, 300);
            git.RegistrosPorPagina.Sum().Should().Be(todos.Count);
            git.LeiturasDaOrdem.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Paginacao_com_merge_e_varias_refs_preserva_ordem_e_grafo(bool merges)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 605, comMerge: true);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var todos = (await leitor.LerAsync(repo.Caminho, "", merges)).Valor;
            todos.Count(c => c.Merge).Should().Be(merges ? 1 : 0);
            todos.Should().Contain(c => c.Refs.Contains("lateral"));
            todos.Count.Should().BeGreaterThan(600);

            await painel.CarregarAsync("", merges);
            foreach (var limite in new[] { 300, 600, todos.Count })
            {
                ConferirTrecho(painel, todos.Take(limite).ToArray());
                painel.PodeCarregarMais.Should().Be(limite < todos.Count);
                await painel.CarregarMaisAsync();
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paginacao_rele_HEAD_movido_e_reconcilia_selecao(bool rebobinar)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            await RodarPaginacaoAsync(git, Git.Em(repo.Caminho).Comando("symbolic-ref").Argumento("HEAD").Argumento("refs/heads/volume"));
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            await painel.CarregarAsync("HEAD", merges: true);
            var selecionada = painel.Selecionada = painel.Visao!.Cast<LinhaDeCommit>().First();

            if (rebobinar)
                await RodarPaginacaoAsync(git, Git.Em(repo.Caminho).Comando("update-ref").Argumento("refs/heads/volume").Argumento("HEAD~2"));
            else
                await ImportarPaginacaoAsync(repo.Caminho, git, 1, anterior: 601);

            await painel.CarregarMaisAsync();
            var atual = (await leitor.LerAsync(repo.Caminho, "HEAD")).Valor;
            atual.Should().HaveCount(rebobinar ? 599 : 602);
            ConferirTrecho(painel, atual.Take(300).ToArray());
            painel.Selecionada?.Commit.Hash.Should().Be(rebobinar ? null : selecionada.Commit.Hash);
            painel.PodeCarregarMais.Should().BeTrue();
            await painel.CarregarMaisAsync();
            ConferirTrecho(painel, atual.Take(600).ToArray());
            painel.PodeCarregarMais.Should().Be(!rebobinar);
        });
    }

    [Fact]
    public void Falha_da_pagina_preserva_recorte_e_selecao_e_permite_tentar_novamente()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var todos = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            await painel.CarregarAsync("volume", merges: true);
            var hash = (painel.Selecionada = painel.Visao!.Cast<LinhaDeCommit>().Last()).Commit.Hash;

            git.FalharProximaPagina = true;
            await painel.CarregarMaisAsync();
            painel.Status.Should().Contain(GitDaPaginacao.FalhaSimulada);
            ConferirTrecho(painel, todos.Take(300).ToArray());
            painel.Selecionada?.Commit.Hash.Should().Be(hash);
            painel.PodeCarregarMais.Should().BeTrue();

            await painel.CarregarMaisAsync();
            ConferirTrecho(painel, todos.Take(600).ToArray());
            painel.Status.Should().NotContain(GitDaPaginacao.FalhaSimulada);
            painel.Selecionada?.Commit.Hash.Should().Be(hash);
        });
    }

    [Fact]
    public void Fechamento_cancela_pagina_em_curso_e_impede_novas_leituras()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            using var painel = PainelPaginado(repo, git, new LeitorDeHistorico(git));
            await painel.CarregarAsync("volume", merges: true);
            var inicioDaPagina = git.BloquearProximaPagina = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var expansao = painel.CarregarMaisAsync();
            var cancelamento = await inicioDaPagina.Task.WaitAsync(PrazoMapa);

            painel.Dispose();
            var publicacoes = 0;
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PainelDeHistorico.Visao)) publicacoes++;
            };
            await expansao.WaitAsync(PrazoMapa);
            await painel.CarregarMaisAsync();

            cancelamento.IsCancellationRequested.Should().BeTrue();
            painel.Visao.Should().BeNull();
            painel.PodeCarregarMais.Should().BeFalse();
            publicacoes.Should().Be(0);
            git.Tentativas.Should().Be(2);
            git.RegistrosPorPagina.Should().Equal(301);
        });
    }

    [Fact]
    public void Filtros_pesquisam_alem_da_primeira_pagina_e_limpar_retorna_ao_recorte()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPaginacao();
            await ImportarPaginacaoAsync(repo.Caminho, git, 601);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var todos = (await leitor.LerAsync(repo.Caminho, "volume")).Valor;
            await painel.CarregarAsync("volume", merges: true);
            ConferirTrecho(painel, todos.Take(300).ToArray());

            FiltroHistorico[] filtros = [new(Texto: "fora-do-recorte"), new(Autor: "Autor Antigo"), new(Ate: todos[^1].Data)];
            foreach (var filtro in filtros)
            {
                await painel.CarregarAsync("volume", merges: true, filtro: filtro);
                ConferirTrecho(painel, [todos[^1]]);
                painel.PodeCarregarMais.Should().BeFalse();
            }

            await painel.CarregarAsync("volume", merges: true, filtro: new());
            ConferirTrecho(painel, todos.Take(300).ToArray());
            painel.PodeCarregarMais.Should().BeTrue();
            git.RegistrosPorPagina.Should().Equal(301, 301);
        });
    }

    static PainelDeHistorico PainelPaginado(RepositorioDescartavel repo, IGit git, LeitorDeHistorico leitor) =>
        new(repo.ComoProjeto(), leitor, new LeitorDeDetalhes(git), somenteConsulta: true);

    static void ConferirTrecho(PainelDeHistorico painel, IReadOnlyList<CommitLinha> esperados)
    {
        var linhas = painel.Visao!.Cast<LinhaDeCommit>().ToArray();
        linhas.Select(l => l.Commit.Hash).Should().Equal(esperados.Select(c => c.Hash));
        linhas.Select(l => l.Commit.Refs).Should().Equal(esperados.Select(c => c.Refs));
        linhas.Select(l => l.Commit.Pais).Should().BeEquivalentTo(esperados.Select(c => c.Pais), opcoes => opcoes.WithStrictOrdering());
        linhas.Select(l => l.Grafo).Should().BeEquivalentTo(GrafoDeCommits.Montar(esperados),
            opcoes => opcoes.WithStrictOrdering());
    }

    static async Task ImportarPaginacaoAsync(string repo, IGit git, int total, bool comMerge = false, int anterior = 0)
    {
        var entrada = new StringBuilder();
        for (var i = anterior; i < anterior + total; i++)
        {
            if (comMerge && i == 302)
                AcrescentarCommit(entrada, "lateral", i, origem: ":302");
            AcrescentarCommit(entrada, "volume", i, marca: i + 1,
                origem: i == anterior && anterior > 0 ? "refs/heads/volume^0" : null,
                merge: comMerge && i == 305 ? "refs/heads/lateral" : null);
        }

        await RodarPaginacaoAsync(git, Git.Em(repo).Comando("fast-import").Opcao("--quiet")
            .ComEntrada(Encoding.UTF8.GetBytes(entrada.ToString())));
    }

    static void AcrescentarCommit(StringBuilder entrada, string branch, int indice, int? marca = null,
        string? origem = null, string? merge = null)
    {
        var autor = indice == 0 ? "Autor Antigo" : "Teste";
        var assunto = indice == 0 ? "fora-do-recorte" : branch;
        var instante = indice == 0 ? 1699913600 : 1700000000 + indice;
        entrada.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\n");
        if (marca is not null) entrada.Append(CultureInfo.InvariantCulture, $"mark :{marca}\n");
        entrada.Append(CultureInfo.InvariantCulture,
            $"committer {autor} <teste@example.test> {instante} +0000\ndata {assunto.Length + 1}\n{assunto}\n");
        if (origem is not null) entrada.Append(CultureInfo.InvariantCulture, $"from {origem}\n");
        if (merge is not null) entrada.Append(CultureInfo.InvariantCulture, $"merge {merge}\n");
        entrada.Append('\n');
    }

    static async Task RodarPaginacaoAsync(IGit git, GitArgs args)
    {
        var resultado = await git.ExecutarAsync(args);
        resultado.EhOk.Should().BeTrue(resultado.EhOk ? "" : resultado.Erro.Causa);
    }

    sealed class GitDaPaginacao : IGit
    {
        readonly GitExecutor _git = GitDeTeste.Criar();

        public const string FalhaSimulada = "falha simulada na pagina";
        public TaskCompletionSource<CancellationToken>? BloquearProximaPagina { get; set; }
        public bool FalharProximaPagina { get; set; }
        public bool FalharProximaFotografia { get; set; }
        public Func<Task>? DepoisDaPagina { get; set; }
        public List<int> RegistrosPorPagina { get; } = [];
        public int Tentativas { get; private set; }
        public int LeiturasDaOrdem { get; private set; }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            _git.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos[0] == "rev-list") LeiturasDaOrdem++;
            if (args.Argumentos[0] == "for-each-ref" && FalharProximaFotografia)
            {
                FalharProximaFotografia = false;
                return Resultado.Falha<SaidaProcesso>(FalhaSimulada);
            }
            if (args.Argumentos[0] != "log" || !args.Argumentos.Any(a => a is "--max-count" or "--no-walk=unsorted"))
                return await _git.ExecutarAsync(args, cancelar);
            Tentativas++;
            if (FalharProximaPagina)
            {
                FalharProximaPagina = false;
                return Resultado.Falha<SaidaProcesso>(FalhaSimulada);
            }
            if (BloquearProximaPagina is { } bloqueio)
            {
                BloquearProximaPagina = null;
                bloqueio.SetResult(cancelar);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancelar);
            }

            var saida = await _git.ExecutarAsync(args, cancelar);
            if (saida.EhOk) RegistrosPorPagina.Add(saida.Valor.Linhas().Count);
            if (DepoisDaPagina is { } depois)
            {
                DepoisDaPagina = null;
                await depois();
            }
            return saida;
        }
    }
}
