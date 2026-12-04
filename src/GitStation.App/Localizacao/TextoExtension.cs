using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace GitStation.App.Localizacao;

public sealed record IdiomaDaInterface(string Codigo, string Nome);

public static class IdiomasDaInterface
{
    static readonly IdiomaDaInterface _portugues = new("pt-BR", "Português (Brasil)");
    public static IReadOnlyList<IdiomaDaInterface> Disponiveis { get; } =
        Array.AsReadOnly<IdiomaDaInterface>([_portugues, new("en", "English (preview)")]);

    public static IdiomaDaInterface Buscar(string? codigo) =>
        Disponiveis.FirstOrDefault(i => string.Equals(i.Codigo, codigo, StringComparison.OrdinalIgnoreCase)) ?? _portugues;

    public static void Aplicar(string? codigo)
    {
        var cultura = CultureInfo.GetCultureInfo(Buscar(codigo).Codigo);
        CultureInfo.DefaultThreadCurrentUICulture = cultura;
        CultureInfo.CurrentUICulture = cultura;
    }
}

public static class Textos
{
    static readonly ResourceManager _recursos = new("GitStation.App.Localizacao.Textos", typeof(Textos).Assembly);

    public static string Ler(string chave) => _recursos.GetString(chave, CultureInfo.CurrentUICulture) ?? chave;

    public static string Formatar(string chave, params object?[] argumentos) =>
        string.Format(CultureInfo.CurrentCulture, Ler(chave), argumentos);
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class TextoExtension(string chave) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Textos.Ler(chave);
}
