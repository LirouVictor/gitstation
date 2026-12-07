using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace GitStation.Tests;

/// <summary>As mensagens do Core seguem o idioma da interface; a suíte confere os textos em português em qualquer máquina.</summary>
internal static class IdiomaDosTestes
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "Fixa o idioma antes das threads dos testes.")]
    internal static void Inicializar()
    {
        var portugues = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentUICulture = portugues;
        CultureInfo.CurrentUICulture = portugues;
    }
}
