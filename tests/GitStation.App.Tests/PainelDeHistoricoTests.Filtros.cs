using System.ComponentModel;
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
    [Fact]
    public void Rajada_e_limpeza_publicam_so_o_filtro_atual_com_selecao_marcacao_e_ordem()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("z.txt", "z\n", "vendas zeta");
        repo.Commitar("a.txt", "a\n", "vendas alfa");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = GitDeTeste.Criar();
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git));
            await painel.CarregarAsync("HEAD", merges: true);
            var inicial = painel.Visao!;
            var zeta = inicial.Cast<LinhaDeCommit>().Single(l => l.Assunto == "vendas zeta");
            var publicacoes = new List<int>();
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(painel.Visao) && painel.Visao is { } visao)
                    publicacoes.Add(visao.Cast<LinhaDeCommit>().Count());
            };

            var filtrou = AguardarVisaoAsync(painel, 2);
            painel.Filtrar(new(Texto: "alfa"));
            painel.Filtrar(new(Texto: "zeta"));
            painel.Filtrar(new(Texto: "vendas"));
            inicial.SortDescriptions.Add(new(nameof(LinhaDeCommit.Assunto), ListSortDirection.Descending));
            painel.Selecionada = zeta;
            zeta.Marcado = true;
            await filtrou;

            publicacoes.Should().Equal(2);
            var linhas = painel.Visao!.Cast<LinhaDeCommit>().ToArray();
            linhas.Select(l => l.Assunto).Should().Equal("vendas zeta", "vendas alfa");
            painel.Selecionada.Should().BeSameAs(linhas[0]);
            linhas[0].Marcado.Should().BeTrue();
            linhas[0].Grafo!.PaisOcultos.Should().BeTrue();
            linhas[1].Grafo!.Pais.Should().Equal(0);

            var limpou = AguardarVisaoAsync(painel, 3);
            painel.Filtrar(new(Texto: "inexistente"));
            painel.Filtrar(new());
            await limpou;
            publicacoes.Should().Equal(2, 3);
            painel.Selecionada!.Commit.Hash.Should().Be(zeta.Commit.Hash);
            painel.Selecionada.Marcado.Should().BeTrue();
        });
    }

    [Fact]
    public void Troca_de_branch_e_falha_descartam_filtros_do_historico_anterior()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "vendas somente em main");
        var nova = repo.Rodar("rev-parse", "HEAD~1");
        repo.Rodar("branch", "outra", nova);
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = GitDeTeste.Criar();
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git), somenteConsulta: true);
            await painel.CarregarAsync("HEAD", merges: true);
            var publicacoes = new List<string[]>();
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(painel.Visao) && painel.Visao is { } visao)
                    publicacoes.Add(visao.Cast<LinhaDeCommit>().Select(l => l.Commit.Hash).ToArray());
            };

            painel.Filtrar(new(Texto: "vendas"));
            var trocou = painel.CarregarAsync("outra", merges: true);
            painel.Filtrar(new(Texto: "inicial"));
            await trocou;
            publicacoes.Should().ContainSingle().Which.Should().Equal(nova);

            painel.Filtrar(new(Texto: "vendas"));
            await painel.CarregarAsync("nao-existe", merges: true);
            publicacoes.Should().ContainSingle();
            painel.Visao.Should().BeNull();
            painel.Status.Should().Be("Branch não encontrada");
        });
    }

    [Fact]
    public void Filtro_recebe_mapa_tardio_e_fechamento_descarta_proxima_visao()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "vendas");
        var hash = repo.Rodar("rev-parse", "HEAD");
        var git = new GitComMapaControlado();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git));
            var abriu = AguardarVisaoAsync(painel, 2);
            var carga = painel.CarregarAsync("HEAD", merges: true);
            var mapa = await git.ProximaLeituraAsync();
            await abriu;

            var filtrou = AguardarVisaoAsync(painel, 1);
            painel.Filtrar(new(Texto: "vendas"));
            mapa.Responder(hash, "mapeada");
            await Task.WhenAll(carga, filtrou);
            var linha = painel.Visao!.Cast<LinhaDeCommit>().Single();
            linha.Mapa.Should().BeSameAs(painel.Mapa);
            linha.Mapa!.De(hash).Should().Equal("mapeada");

            var publicacoes = 0;
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(painel.Visao) && painel.Visao is not null) publicacoes++;
            };
            var pendente = painel.FiltrarAsync(new());
            await System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeAsync(painel.Dispose);
            await pendente.WaitAsync(PrazoMapa);
            publicacoes.Should().Be(0);
            painel.Visao.Should().BeNull();
        });
    }

    [Fact]
    public void Falha_ao_paginar_publica_o_filtro_atual_no_recorte_e_permite_tentar_de_novo()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitComFalhaNaProximaPagina(GitDeTeste.Criar());
            await CriarHistoricoLongoAsync(repo.Caminho, git);
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git), somenteConsulta: true);
            await painel.CarregarAsync("volume", merges: true);

            var falhou = painel.CarregarMaisAsync();
            painel.Filtrar(new(Texto: "fora-do-recorte"));
            await falhou;
            painel.Visao!.Cast<LinhaDeCommit>().Should().BeEmpty();
            painel.Status.Should().Contain("falha simulada na próxima página");

            await painel.CarregarMaisAsync();
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle(l => l.Assunto == "fora-do-recorte");
            painel.Status.Should().Be("1 de 311 commits");
        });
    }

    sealed class GitComFalhaNaProximaPagina(IGit git) : IGit
    {
        int _falhar = 1;

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            git.ExecutarBrutoAsync(args, cancelar);

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) =>
            args.Argumentos[0] == "log" && args.Argumentos.Contains("--no-walk=unsorted") && Interlocked.Exchange(ref _falhar, 0) == 1
                ? Task.FromResult(Resultado.Falha<SaidaProcesso>("falha simulada na próxima página"))
                : git.ExecutarAsync(args, cancelar);
    }

    static async Task AguardarVisaoAsync(PainelDeHistorico painel, int quantidade)
    {
        var publicada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void AoMudar(object? _, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(painel.Visao) && painel.Visao?.Cast<LinhaDeCommit>().Count() == quantidade)
                publicada.TrySetResult();
        }

        painel.PropertyChanged += AoMudar;
        try
        {
            await publicada.Task.WaitAsync(PrazoMapa);
        }
        finally
        {
            painel.PropertyChanged -= AoMudar;
        }
    }
}
