using GitStation.Core.Diff;

namespace GitStation.Tests.Diff;

public sealed class LocalDaAlteracaoTests
{
    [Theory]
    [InlineData("M ", "Staging")]
    [InlineData(" M", "Área de trabalho")]
    [InlineData("MM", "Staging e área de trabalho")]
    [InlineData("??", "Fora do Git")]
    [InlineData("UU", "Conflito")]
    public void Classifica_o_status_por_coluna(string codigo, string esperado)
    {
        var arquivo = ArquivoAlterado.LerStatus(codigo + " arquivo.txt\0").Single();
        arquivo.LocalDaAlteracao.Should().Be(esperado);
    }
}
