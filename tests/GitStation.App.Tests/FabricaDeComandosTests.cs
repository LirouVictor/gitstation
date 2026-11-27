using GitStation.App.Controles;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

public class FabricaDeComandosTests
{
    [Theory]
    [InlineData("ArrowSync", SymbolRegular.ArrowSync24)]
    [InlineData("WindowConsole", SymbolRegular.WindowConsole20)]
    [InlineData("Merge", SymbolRegular.Merge24)]
    [InlineData("ArrowSwap", SymbolRegular.ArrowSwap24)]
    public void Nome_do_catalogo_vira_o_simbolo_mesmo_quando_so_existe_em_20(string nome, SymbolRegular esperado) =>
        FabricaDeComandos.Icone(nome).Should().Be(esperado);

    [Fact]
    public void Nome_desconhecido_cai_no_icone_generico() => FabricaDeComandos.Icone("NaoExiste").Should().Be(SymbolRegular.Apps24);
}
