using GitStation.App.Modulos.Diff.Rolagem;

namespace GitStation.App.Tests;

public sealed class RolagemDoDiffTests
{
    [Theory]
    [InlineData(false, 300, 600, true)]   // meia tela por quadro: ilegível, adia
    [InlineData(false, 100, 600, false)]  // 1/6 de tela: ainda lê, mantém as cores
    [InlineData(true, 100, 600, true)]    // já adiada e acima de 1/12: não pisca
    [InlineData(true, 30, 600, false)]    // desacelerou: as cores voltam
    public void Sintaxe_fica_adiada_so_na_rolagem_rapida(bool adiada, double salto, double tela, bool esperado) =>
        ControladorRolagem.SintaxeAdiadaApos(adiada, salto, tela).Should().Be(esperado);
}