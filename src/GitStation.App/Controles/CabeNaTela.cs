using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GitStation.App.Controles;

/// <summary>
/// Garante que a janela caiba na área de trabalho. Os tamanhos fixos do XAML (1280×780 na principal, 1500×900 no Diff,
/// 760×860 em Sobre) passam da tela de um notebook 1366×768: a barra de título nascia fora da tela e não dava para arrastar.
/// Usa a área de trabalho do monitor em que o Windows posicionou a janela e o DPI desse monitor.
/// </summary>
public static class CabeNaTela
{
    public const double Margem = 8;

    /// <summary>O tamanho pedido, reduzido para caber em <paramref name="area"/> com margem, sem passar do mínimo da janela.</summary>
    public static Size Ajustar(Size pedido, Size area, Size minimo)
    {
        static double Eixo(double pedido, double area, double minimo) =>
            double.IsNaN(pedido) ? pedido : Math.Max(Math.Min(pedido, area - (2 * Margem)), Math.Min(minimo, area));
        return new Size(Eixo(pedido.Width, area.Width, minimo.Width), Eixo(pedido.Height, area.Height, minimo.Height));
    }

    /// <summary>Posição que traz o retângulo para dentro da área de trabalho do monitor de destino.</summary>
    public static Point Posicionar(Rect janela, Rect area)
    {
        var x = Math.Max(area.Left, Math.Min(janela.Left, area.Right - janela.Width));
        var y = Math.Max(area.Top, Math.Min(janela.Top, area.Bottom - janela.Height));
        return new Point(x, y);
    }

    public static void Ligar(Window janela) => janela.Loaded += (_, _) => AjustarNaAbertura(janela);

    static void AjustarNaAbertura(Window janela)
    {
        if (janela.WindowState != WindowState.Normal) return;
        var hwnd = new WindowInteropHelper(janela).Handle;
        if (!GetWindowRect(hwnd, out var limites)) return;

        const uint MonitorMaisProximo = 2;
        var monitor = MonitorFromWindow(hwnd, MonitorMaisProximo);
        var info = new InfoDoMonitor { Tamanho = Marshal.SizeOf<InfoDoMonitor>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) return;

        var dpi = VisualTreeHelper.GetDpi(janela);
        var area = info.AreaUtil.Retangulo;
        var atual = limites.Retangulo;
        var tamanho = Ajustar(
            new Size(atual.Width / dpi.DpiScaleX, atual.Height / dpi.DpiScaleY),
            new Size(area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY),
            new Size(janela.MinWidth, janela.MinHeight));
        var ajustado = new Rect(atual.Location, new Size(Math.Floor(tamanho.Width * dpi.DpiScaleX), Math.Floor(tamanho.Height * dpi.DpiScaleY)));
        ajustado.Location = Posicionar(ajustado, area);
        if (ajustado == atual) return;

        // Limita só os limites iniciais. MaxHeight cortaria a borda extra que o Windows usa quando a janela é maximizada.
        const uint SemMudarOrdemOuAtivar = 0x0004 | 0x0010;
        SetWindowPos(hwnd, 0, (int)ajustado.X, (int)ajustado.Y, (int)ajustado.Width, (int)ajustado.Height, SemMudarOrdemOuAtivar);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Limites
    {
        public int Esquerda, Topo, Direita, Base;

        public readonly Rect Retangulo => new(Esquerda, Topo, Direita - Esquerda, Base - Topo);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct InfoDoMonitor
    {
        public int Tamanho;
        public Limites Monitor, AreaUtil;
        public uint Flags;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern nint MonitorFromWindow(nint janela, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(nint monitor, ref InfoDoMonitor info);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetWindowRect(nint janela, out Limites limites);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowPos(nint janela, nint ordem, int x, int y, int largura, int altura, uint flags);
}
