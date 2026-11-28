namespace GitStation.Core.Personalizacao;

/// <summary>
/// Fonte do editor de código como as telas a usam: família já com as alternativas (a escolhida pode ter sido desinstalada),
/// tamanho dentro da faixa e ligaduras. Monta-se das <see cref="PreferenciasDeAparencia"/> com <see cref="De"/>.
/// </summary>
public sealed record FonteDoEditor(string Familia, int Tamanho, bool Ligaduras)
{
    public const string FamiliaPadrao = "Cascadia Mono";
    public const int TamanhoPadrao = 13;
    public const int TamanhoMinimo = 9;
    public const int TamanhoMaximo = 24;

    /// <summary>Alternativas depois da escolhida: o Monaco (CSS) e o WPF caem na primeira que existir.</summary>
    public static IReadOnlyList<string> Alternativas { get; } = ["Cascadia Mono", "Consolas", "Courier New"];

    public static IReadOnlyList<int> Tamanhos { get; } = Enumerable.Range(TamanhoMinimo, TamanhoMaximo - TamanhoMinimo + 1).ToArray();

    public static FonteDoEditor De(PreferenciasDeAparencia p) => new(
        string.IsNullOrWhiteSpace(p.FamiliaDoEditor) ? FamiliaPadrao : p.FamiliaDoEditor.Trim(),
        Math.Clamp(p.TamanhoDoEditor, TamanhoMinimo, TamanhoMaximo),
        p.LigadurasNoEditor);

    /// <summary>A escolhida e as alternativas, sem repetir: "JetBrains Mono, Cascadia Mono, Consolas, Courier New".</summary>
    public IReadOnlyList<string> ComAlternativas() =>
        [Familia, .. Alternativas.Where(a => !a.Equals(Familia, StringComparison.OrdinalIgnoreCase))];
}
