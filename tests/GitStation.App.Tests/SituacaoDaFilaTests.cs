using GitStation.App.Modulos.CherryPick;

namespace GitStation.App.Tests;

public class SituacaoDaFilaTests
{
    [Theory]
    [InlineData("Aplicado", "aplicado", "Aplicado")]
    [InlineData("Aplicado", "aplicado com solução manual", "Aplicado com solução manual")]
    [InlineData("Conflito", "1 arquivo em conflito", "1 arquivo em conflito")]
    [InlineData("Erro", "falha ao ler o commit", "Erro: falha ao ler o commit")]
    [InlineData("Pendente", "", "Pendente")]
    public void Rotulo_e_detalhe_nao_repetem_a_palavra(string rotulo, string detalhe, string esperado) =>
        PassoDaFila.Juntar(rotulo, detalhe).Should().Be(esperado);
}
