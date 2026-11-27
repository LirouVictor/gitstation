using System.Windows;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

public class CabeNaTelaTests
{
    static readonly Size _notebook = new(1360, 728);

    [Fact]
    public void Janela_maior_que_a_tela_encolhe_com_margem()
    {
        var tamanho = CabeNaTela.Ajustar(new Size(1500, 900), _notebook, new Size(760, 520));

        tamanho.Should().Be(new Size(1360 - (2 * CabeNaTela.Margem), 728 - (2 * CabeNaTela.Margem)));
    }

    [Fact]
    public void Janela_que_cabe_fica_como_esta() =>
        CabeNaTela.Ajustar(new Size(640, 480), _notebook, new Size(0, 0)).Should().Be(new Size(640, 480));

    [Fact]
    public void Nao_encolhe_abaixo_do_minimo_da_janela_se_a_tela_comporta() =>
        CabeNaTela.Ajustar(new Size(900, 700), new Size(800, 600), new Size(790, 590)).Should().Be(new Size(790, 590));

    [Fact]
    public void Altura_automatica_continua_automatica() =>
        double.IsNaN(CabeNaTela.Ajustar(new Size(480, double.NaN), _notebook, new Size(0, 0)).Height).Should().BeTrue();

    [Fact]
    public void Barra_de_titulo_acima_da_tela_volta_para_dentro()
    {
        var area = new Rect(0, 0, 1360, 728);

        CabeNaTela.Posicionar(new Rect(-70, -86, 1344, 712), area).Should().Be(new Point(0, 0));
    }

    [Fact]
    public void Janela_em_outro_monitor_nao_e_movida()
    {
        var area = new Rect(0, 0, 1360, 728);

        CabeNaTela.Posicionar(new Rect(1500, 100, 800, 600), area).Should().Be(new Point(1500, 100));
    }
}
