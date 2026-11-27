using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.JanelaPrincipal;

namespace GitStation.App.Tests;

public class LayoutDasGradesTests
{
    static EtiquetaVisual E(string texto) => new(texto, TomDeCor.Amarelo);

    [Fact]
    public void Situacao_com_ate_duas_etiquetas_fica_inteira()
    {
        IReadOnlyList<EtiquetaVisual> etiquetas = [E("rebase em andamento"), E("1 alterado")];

        EtiquetaVisual.Resumir(etiquetas, 2).Should().Equal(etiquetas);
    }

    [Fact]
    public void Situacao_com_mais_de_duas_mostra_as_primeiras_e_um_contador_neutro()
    {
        var resumo = EtiquetaVisual.Resumir([E("a"), E("b"), E("c"), E("d")], 2);

        resumo.Select(e => e.Texto).Should().Equal("a", "b", "+2");
        resumo[^1].Tom.Should().Be(TomDeCor.Neutro);
    }

    [Theory]
    [InlineData(600, false, false)]
    [InlineData(800, false, true)]
    [InlineData(1000, true, true)]
    public void Historico_esconde_branches_e_referencias_em_painel_estreito(double largura, bool branches, bool referencias) =>
        ColunasDoHistorico.Visiveis(largura).Should().Be((branches, referencias));

    [Theory]
    [InlineData(true, 1280, true)]
    [InlineData(true, 1000, false)]
    [InlineData(false, 1600, false)]
    public void Coluna_pasta_depende_da_escolha_e_da_largura(bool preferida, double largura, bool visivel) =>
        PreferenciasDaJanela.PastaVisivel(preferida, largura).Should().Be(visivel);
}
