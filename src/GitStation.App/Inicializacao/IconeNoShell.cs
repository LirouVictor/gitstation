using System.IO;
using System.Runtime.InteropServices;

namespace GitStation.App.Inicializacao;

/// <summary>
/// Avisa o Explorer de que o ícone do app mudou. Os atalhos do Velopack (AUMID <c>velopack.GitStationApp</c>) apontam para
/// <c>current\GitStation.exe</c>, e a atualização troca o exe no mesmo caminho: o Windows continuava com o ícone guardado
/// no cache por caminho e a barra de tarefas mostrava o "M" das versões antigas, mesmo com o exe novo. Roda depois de
/// instalar e de atualizar (ganchos rápidos do Velopack) e na primeira abertura de cada versão.
/// </summary>
public static class IconeNoShell
{
    const int AssociacaoMudou = 0x08000000; // SHCNE_ASSOCCHANGED: o Explorer descarta o cache de ícones.
    const int ItemMudou = 0x00002000;       // SHCNE_UPDATEITEM
    const uint PorIdList = 0x0000;          // SHCNF_IDLIST
    const uint PorCaminho = 0x0005;         // SHCNF_PATHW
    const uint Esperar = 0x1000;            // SHCNF_FLUSH

    /// <summary>Caminhos avisados: o exe atual e os atalhos do Menu Iniciar e da área de trabalho que existirem.</summary>
    public static IReadOnlyList<string> Caminhos(string exe, string menuIniciar, string areaDeTrabalho) =>
        [exe, .. new[] { Path.Combine(menuIniciar, "GitStation.lnk"), Path.Combine(areaDeTrabalho, "GitStation.lnk") }.Where(File.Exists)];

    public static void Atualizar() => Atualizar(Avisar, Environment.ProcessPath ?? "",
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));

    /// <param name="avisar">Evento do shell e caminho (nulo = aviso geral). Os testes trocam por uma lista.</param>
    public static void Atualizar(Action<int, string?> avisar, string exe, string menuIniciar, string areaDeTrabalho)
    {
        foreach (var caminho in Caminhos(exe, menuIniciar, areaDeTrabalho).Where(c => c.Length > 0)) avisar(ItemMudou, caminho);
        avisar(AssociacaoMudou, null);
    }

    static void Avisar(int evento, string? caminho)
    {
        if (caminho is null)
        {
            SHChangeNotify(evento, PorIdList | Esperar, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        var texto = Marshal.StringToHGlobalUni(caminho);
        try { SHChangeNotify(evento, PorCaminho | Esperar, texto, IntPtr.Zero); }
        finally { Marshal.FreeHGlobal(texto); }
    }

    [DllImport("shell32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern void SHChangeNotify(int evento, uint opcoes, IntPtr item1, IntPtr item2);
}
