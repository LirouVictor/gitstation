using System.Globalization;

namespace GitStation.App.Localizacao;

public sealed record IdiomaDaInterface(string Codigo, string Nome)
{
    public CultureInfo Cultura => CultureInfo.GetCultureInfo(Codigo);
}

/// <summary>
/// Idiomas do seletor em Configurações &gt; Aparência. Para incluir um idioma: crie <c>Textos.&lt;código&gt;.resx</c> (App) e
/// <c>Mensagens.&lt;código&gt;.resx</c> (Core) e acrescente uma linha em <see cref="Disponiveis"/> (veja docs/TRADUCAO.md).
/// O nome fica no próprio idioma, para quem não lê o idioma atual achar o seu.
/// </summary>
public static class IdiomasDaInterface
{
    public static IReadOnlyList<IdiomaDaInterface> Disponiveis { get; } = Array.AsReadOnly<IdiomaDaInterface>(
    [
        new("pt-BR", "Português (Brasil)"),
        new("en", "English"),
    ]);

    static IdiomaDaInterface Padrao => Disponiveis[0];

    static IdiomaDaInterface? _emUso;

    /// <summary>O idioma com que a interface abriu. Trocar a preferência só muda a tela ao reiniciar.</summary>
    public static IdiomaDaInterface EmUso => _emUso ?? Buscar(CultureInfo.CurrentUICulture.Name);

    /// <summary>Código exato ou só a língua ("en-GB" acha "en"); desconhecido ou vazio fica no padrão.</summary>
    public static IdiomaDaInterface Buscar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return Padrao;
        return Disponiveis.FirstOrDefault(i => string.Equals(i.Codigo, codigo, StringComparison.OrdinalIgnoreCase))
            ?? Disponiveis.FirstOrDefault(i => string.Equals(Lingua(i.Codigo), Lingua(codigo), StringComparison.OrdinalIgnoreCase))
            ?? Padrao;
    }

    static string Lingua(string codigo) => codigo.Split('-')[0];

    /// <summary>Na abertura, antes da primeira janela. Vale também para as threads do Core (mensagens da Saída, erros).</summary>
    public static void Aplicar(string? codigo)
    {
        var idioma = Buscar(codigo);
        var cultura = idioma.Cultura;
        CultureInfo.DefaultThreadCurrentUICulture = cultura;
        CultureInfo.CurrentUICulture = cultura;
        _emUso = idioma;
    }
}
