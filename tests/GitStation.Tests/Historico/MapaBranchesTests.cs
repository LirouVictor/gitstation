using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

public sealed class MapaBranchesTests
{
    [Fact]
    public void Propaga_em_merges_sem_mudar_a_ordem_das_branches_nem_os_conjuntos_dos_filhos()
    {
        var pontas = Enumerable.Range(0, 130).Select(i => ($"branch-{i}", i % 2 == 0 ? "merge" : "outro")).ToArray();
        var mapa = MapaBranches.Montar([.. pontas, ("fora", "ausente")],
            ["merge lado base", "outro base", "lado raiz", "base raiz", "raiz", "isolado"]);

        var esquerda = pontas.Where((_, i) => i % 2 == 0).Select(p => p.Item1);
        var direita = pontas.Where((_, i) => i % 2 != 0).Select(p => p.Item1);
        mapa.De("merge").Should().Equal(esquerda);
        mapa.De("lado").Should().Equal(esquerda);
        mapa.De("outro").Should().Equal(direita);
        mapa.De("base").Should().Equal(pontas.Select(p => p.Item1));
        mapa.De("raiz").Should().Equal(pontas.Select(p => p.Item1));
        mapa.De("isolado").Should().BeEmpty();
        mapa.De("ausente").Should().BeEmpty();
        mapa.Commits.Should().Be(6);
        mapa.Branches.Should().Be(131);
    }

    [Fact]
    public void Aceita_historico_sem_branches()
    {
        var mapa = MapaBranches.Montar([], ["filho pai", "pai"]);

        mapa.De("pai").Should().BeEmpty();
        mapa.Commits.Should().Be(2);
        mapa.Branches.Should().Be(0);
    }
}
