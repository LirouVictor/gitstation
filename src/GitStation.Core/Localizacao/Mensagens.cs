using System.Globalization;
using System.Resources;

namespace GitStation.Core.Localizacao;

/// <summary>
/// Mensagens que o Core mostra ao usuário (Saída, erros, prévias, resumos), em <c>Mensagens.resx</c> e traduções.
/// Seguem a <see cref="CultureInfo.CurrentUICulture"/>; o app define a padrão das threads ao abrir, então as operações em
/// segundo plano falam o mesmo idioma da tela. Chave sem tradução cai no português.
/// </summary>
public static class Mensagens
{
    static readonly ResourceManager _recursos = new("GitStation.Core.Localizacao.Mensagens", typeof(Mensagens).Assembly);

    public static string Ler(string chave) => LerEm(chave, CultureInfo.CurrentUICulture);

    public static string LerEm(string chave, CultureInfo cultura) => _recursos.GetString(chave, cultura) ?? chave;

    public static string Formatar(string chave, params object?[] argumentos) =>
        string.Format(CultureInfo.CurrentCulture, Ler(chave), argumentos);

    /// <summary>Se a chave existe no português (a lista completa). Usado pelos testes e pelo <see cref="Plural"/>.</summary>
    public static bool Existe(string chave) => _recursos.GetString(chave, CultureInfo.InvariantCulture) is not null;
}
