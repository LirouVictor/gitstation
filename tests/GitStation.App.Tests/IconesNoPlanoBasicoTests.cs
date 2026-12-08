using System.IO;
using System.Text.RegularExpressions;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

/// <summary>
/// O SymbolIcon do WPF UI desenha o símbolo como um único char. Um símbolo com código acima de U+FFFF (FolderSearch24 é U+F038F)
/// perde o começo e vira um caractere de outra fonte (U+038F, "Ώ"), que aparece torto ao lado do texto da pílula.
/// </summary>
public sealed partial class IconesNoPlanoBasicoTests
{
    [Fact]
    public void Icones_usados_no_app_cabem_num_char()
    {
        var pasta = Path.Combine(ArquivosDeTraducaoTests.Raiz(), "src", "GitStation.App");
        var achados = new List<string>();
        foreach (var arquivo in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories).Where(Fonte))
        {
            var xaml = arquivo.EndsWith(".xaml", StringComparison.Ordinal);
            foreach (Match achado in (xaml ? IconeNoXaml() : IconeNoCodigo()).Matches(File.ReadAllText(arquivo)))
            {
                var nome = achado.Groups[1].Success ? achado.Groups[1].Value : achado.Groups[2].Value;
                if (Simbolo(nome) is { } simbolo && (int)simbolo > char.MaxValue)
                    achados.Add($"{Path.GetRelativePath(pasta, arquivo)}: {nome} (U+{(int)simbolo:X})");
            }
        }

        achados.Should().BeEmpty("o SymbolIcon só desenha símbolos até U+FFFF; use um equivalente do plano básico");
    }

    [Fact]
    public void O_teste_reconhece_simbolo_fora_do_plano_basico() =>
        ((int)Simbolo("FolderSearch")!.Value).Should().BeGreaterThan(char.MaxValue);

    static bool Fonte(string arquivo)
    {
        var separador = Path.DirectorySeparatorChar;
        return (arquivo.EndsWith(".xaml", StringComparison.Ordinal) || arquivo.EndsWith(".cs", StringComparison.Ordinal))
            && !arquivo.Contains($"{separador}bin{separador}", StringComparison.Ordinal)
            && !arquivo.Contains($"{separador}obj{separador}", StringComparison.Ordinal);
    }

    /// <summary>Como a FabricaDeComandos lê os nomes do catálogo ("FolderOpen"): exato, com 24 ou com 20.</summary>
    static SymbolRegular? Simbolo(string nome) =>
        Enum.TryParse<SymbolRegular>(nome, out var simbolo) || Enum.TryParse(nome + "24", out simbolo) || Enum.TryParse(nome + "20", out simbolo)
            ? simbolo
            : null;

    [GeneratedRegex(@"\b(?:Icone|Symbol)=""([A-Za-z]\w*)""")]
    private static partial Regex IconeNoXaml();

    // SymbolRegular.X e nomes do catálogo de comandos e dos menus, que chegam como texto ("FolderOpen").
    [GeneratedRegex(@"SymbolRegular\.(\w+)|""([A-Z][A-Za-z]*\d*)""")]
    private static partial Regex IconeNoCodigo();
}
