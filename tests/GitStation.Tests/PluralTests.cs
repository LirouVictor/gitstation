namespace GitStation.Tests;

public class PluralTests
{
    [Theory]
    [InlineData(0, "0 arquivos")]
    [InlineData(1, "1 arquivo")]
    [InlineData(2, "2 arquivos")]
    public void Concorda_com_a_quantidade(int quantidade, string esperado) => Plural.De(quantidade, "arquivo").Should().Be(esperado);

    [Fact]
    public void Usa_o_plural_informado_quando_nao_e_so_acrescentar_s()
    {
        Plural.De(1, "branch", "branches").Should().Be("1 branch");
        Plural.De(3, "linha mudou", "linhas mudaram").Should().Be("3 linhas mudaram");
    }
}
