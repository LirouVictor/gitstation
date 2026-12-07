using System.Globalization;

namespace GitStation.Tests;

public class PluralTests
{
    [Theory]
    [InlineData("pt-BR", 0, "0 arquivos")]
    [InlineData("pt-BR", 1, "1 arquivo")]
    [InlineData("pt-BR", 2, "2 arquivos")]
    [InlineData("en", 0, "0 files")]
    [InlineData("en", 1, "1 file")]
    [InlineData("en", 2, "2 files")]
    public void Concorda_com_a_quantidade_no_idioma_da_interface(string cultura, int quantidade, string esperado) =>
        EmIdioma(cultura, () => Plural.De(quantidade, "Arquivos")).Should().Be(esperado);

    [Theory]
    [InlineData("pt-BR", "1 branch", "3 linhas mudaram")]
    [InlineData("en", "1 branch", "3 lines changed")]
    public void Usa_a_forma_de_cada_idioma_mesmo_quando_nao_e_so_acrescentar_s(string cultura, string umaBranch, string tresLinhas)
    {
        EmIdioma(cultura, () => Plural.De(1, "Branches")).Should().Be(umaBranch);
        EmIdioma(cultura, () => Plural.De(3, "LinhasMudaram")).Should().Be(tresLinhas);
    }

    static string EmIdioma(string cultura, Func<string> ler)
    {
        var anterior = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultura);
            return ler();
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }
}
