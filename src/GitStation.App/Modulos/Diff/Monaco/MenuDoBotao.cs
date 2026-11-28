using System.Windows;
using System.Windows.Controls.Primitives;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Botões com menu ("Exibir ▾", "Os dois ▾") abrem o menu no clique, logo abaixo deles.</summary>
internal static class MenuDoBotao
{
    internal static void Abrir(object botao)
    {
        if (botao is not FrameworkElement { ContextMenu: { } menu } elemento) return;
        menu.PlacementTarget = elemento;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}