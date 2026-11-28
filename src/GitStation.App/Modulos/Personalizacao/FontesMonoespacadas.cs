using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>
/// Fontes monoespaçadas instaladas no Windows, para a fonte do editor. Uma família entra quando tem letras e algarismos e todos
/// têm a mesma largura (i, W, m, 0 e ponto). As conhecidas de programação vêm primeiro, depois as outras em ordem alfabética.
/// A leitura passa por todas as fontes do sistema (uns 100 ms): fica em cache e roda fora da thread da tela.
/// </summary>
public static class FontesMonoespacadas
{
    /// <summary>As de programação mais comuns, na ordem em que aparecem quando estão instaladas.</summary>
    public static IReadOnlyList<string> Preferidas { get; } =
        ["Cascadia Mono", "Cascadia Code", "JetBrains Mono", "Fira Code", "Fira Mono", "Consolas", "Source Code Pro", "Hack", "IBM Plex Mono",
         "Roboto Mono", "Ubuntu Mono", "DejaVu Sans Mono", "Iosevka", "Victor Mono", "Lucida Console", "Courier New"];

    static readonly Lazy<Task<IReadOnlyList<string>>> _instaladas = new(() => Task.Run(Ler));

    public static Task<IReadOnlyList<string>> InstaladasAsync() => _instaladas.Value;

    /// <summary>Preferidas primeiro (na ordem de <see cref="Preferidas"/>), depois o resto em ordem alfabética, sem repetir.</summary>
    public static IReadOnlyList<string> Ordenar(IEnumerable<string> nomes)
    {
        var unicos = nomes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        int Posicao(string nome)
        {
            var i = Preferidas.ToList().FindIndex(p => p.Equals(nome, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? int.MaxValue : i;
        }

        return [.. unicos.OrderBy(Posicao).ThenBy(n => n, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Monoespaçada de texto: tem i, W, m, 0 e ponto, todos com a mesma largura.</summary>
    public static bool EhMonoespacada(FontFamily familia)
    {
        var face = new Typeface(familia, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        if (!face.TryGetGlyphTypeface(out var glifos) || glifos.Symbol) return false;
        double? largura = null;
        foreach (var letra in "iWm0.")
        {
            if (!glifos.CharacterToGlyphMap.TryGetValue(letra, out var glifo)) return false;
            var esta = glifos.AdvanceWidths[glifo];
            if (largura is { } l && Math.Abs(l - esta) > 0.001) return false;
            largura = esta;
        }

        return true;
    }

    static IReadOnlyList<string> Ler()
    {
        var nomes = new List<string>();
        foreach (var familia in Fonts.SystemFontFamilies)
        {
            var nome = Nome(familia);
            // As "@Fonte" são as versões verticais das fontes asiáticas.
            if (nome.Length == 0 || nome.StartsWith('@')) continue;
            try
            {
                if (EhMonoespacada(familia)) nomes.Add(nome);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or FormatException or NotSupportedException)
            {
                // Fonte corrompida ou inacessível: fica de fora da lista.
            }
        }

        return Ordenar(nomes);
    }

    static string Nome(FontFamily familia) =>
        familia.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("en-us"), out var ingles) ? ingles
        : familia.FamilyNames.Values.FirstOrDefault() ?? familia.Source ?? "";
}
