using GitStation.App.Modulos.Diff.Texto;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class NavegacaoHorizontalTests
{
    [Theory]
    [InlineData(0, 164)]
    [InlineData(170, 170)]
    public void Navegacao_revela_mudanca_distante_e_preserva_trecho_ja_visivel(double atual, double esperado)
    {
        var prefixo = "a\t" + new string('x', 80);
        var a = ArquivoTexto.DeTexto(prefixo + " antiga\n");
        var b = ArquivoTexto.DeTexto(prefixo + " nova\n");
        var modelo = new ConstrutorDiff().Construir(a, b);
        var vista = new MontadorVista(modelo, false, false, new HashSet<int>()).Montar();

        NavegacaoHorizontal.Revelar(vista, vista.Blocos.Single(), atual, 30, 2).Should().Be(esperado);
    }
}
