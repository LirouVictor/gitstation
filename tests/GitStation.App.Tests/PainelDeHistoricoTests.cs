using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Historico;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed class PainelDeHistoricoTests
{
    [Fact]
    public void Reaproveita_grafo_completo_e_atualiza_linhas_ate_a_proxima_leitura()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "conteúdo\n", "filtro-especifico");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = GitDeTeste.Criar();
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), null!);
            await painel.CarregarAsync("HEAD", merges: true);

            var inicial = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Assunto == "Commit inicial");
            var grafo = inicial.Grafo;
            grafo.Should().NotBeNull();
            inicial.Mapa.Should().NotBeNull();
            inicial.Marcado = true;

            painel.Filtrar(new(Texto: "filtro-especifico"));
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle();
            painel.Filtrar(new(Autor: "Teste"));
            var ampla = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice);
            ampla.Grafo.Should().BeSameAs(grafo);
            ampla.Marcado.Should().BeTrue();
            ampla.Mapa.Should().BeSameAs(inicial.Mapa);

            painel.Filtrar(new());
            painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice).Grafo.Should().BeSameAs(grafo);
            await Task.Run(() => repo.Commitar("b.txt", "outro conteúdo\n", "novo commit"));
            await painel.CarregarAsync("HEAD", merges: true, atualizarBranches: true);

            var recarregada = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Commit.Hash == inicial.Commit.Hash);
            recarregada.Grafo.Should().NotBeSameAs(grafo);
            recarregada.Marcado.Should().BeTrue();
            recarregada.Mapa.Should().NotBeSameAs(inicial.Mapa);

            await painel.CarregarAsync("revisao-inexistente", merges: true);
            var erro = painel.Status;
            painel.Filtrar(new(Autor: "Teste"));
            painel.Visao.Should().BeNull();
            painel.Status.Should().Be(erro);
        });
    }
}
