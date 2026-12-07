using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace GitStation.App.Localizacao;

/// <summary>Textos da interface (<c>Textos.resx</c> e traduções). Chave sem tradução cai no português.</summary>
public static class Textos
{
    static readonly ResourceManager _recursos = new("GitStation.App.Localizacao.Textos", typeof(Textos).Assembly);

    public static string Ler(string chave) => LerEm(chave, CultureInfo.CurrentUICulture);

    /// <summary>Num idioma que não é o da tela (ex.: o aviso de reinício já no idioma escolhido).</summary>
    public static string LerEm(string chave, CultureInfo cultura) => _recursos.GetString(chave, cultura) ?? chave;

    /// <summary>Chaves do português (a lista completa), para quem leva um grupo de textos adiante, como a página do Monaco.</summary>
    public static IReadOnlyList<string> ChavesComPrefixo(string prefixo) =>
        [.. (_recursos.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false) ?? throw new InvalidOperationException("Textos.resx ausente"))
            .Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key)
            .Where(k => k.StartsWith(prefixo, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    public static string Formatar(string chave, params object?[] argumentos) =>
        string.Format(CultureInfo.CurrentCulture, Ler(chave), argumentos);
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class TextoExtension(string chave) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Textos.Ler(chave);
}
