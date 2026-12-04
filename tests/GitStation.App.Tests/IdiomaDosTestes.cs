using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using GitStation.App.Localizacao;

namespace GitStation.App.Tests;

internal static class IdiomaDosTestes
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255", Justification = "Fixa o idioma padrão da suíte antes de criar o dispatcher do WPF e as threads dos testes.")]
    internal static void Inicializar() => IdiomasDaInterface.Aplicar(null);
}
