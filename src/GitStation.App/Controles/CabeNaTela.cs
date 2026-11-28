using System.Windows;

namespace GitStation.App.Controles;

/// <summary>
/// Garante que a janela caiba na área de trabalho. Os tamanhos fixos do XAML (1280×780 na principal, 1500×900 no Diff,
/// 760×860 em Sobre) passam da tela de um notebook 1366×768: a barra de título nascia fora da tela e não dava para arrastar.
/// Usa a área de trabalho do monitor principal (<see cref="SystemParameters.WorkArea"/>); janela cujo centro está em outro
/// monitor não é movida.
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

    /// <summary>Posição que traz o retângulo para dentro da área, se o centro dele estiver nela; senão, a mesma.</summary>
    public static Point Posicionar(Rect janela, Rect area)
    {
        var centro = new Point(janela.Left + (janela.Width / 2), janela.Top + (janela.Height / 2));
        if (!area.Contains(centro)) return janela.TopLeft;
        var x = Math.Max(area.Left, Math.Min(janela.Left, area.Right - janela.Width));
        var y = Math.Max(area.Top, Math.Min(janela.Top, area.Bottom - janela.Height));
        return new Point(x, y);
    }

    public static void Ligar(Window janela)
    {
        janela.SourceInitialized += (_, _) => AjustarTamanho(janela);
        janela.Loaded += (_, _) => AjustarPosicao(janela);
    }

    static void AjustarTamanho(Window janela)
    {
        var area = SystemParameters.WorkArea;
        var tamanho = Ajustar(new Size(janela.Width, janela.Height), area.Size, new Size(janela.MinWidth, janela.MinHeight));
        if (!double.IsNaN(tamanho.Width)) janela.Width = tamanho.Width;
        if (!double.IsNaN(tamanho.Height)) janela.Height = tamanho.Height;
        // Sem MaxHeight: maximizada, o Windows dá à janela a área de trabalho mais 8 px de borda de cada lado. Limitar a
        // altura à área de trabalho deixava os últimos 8 px sem pintar (faixa branca) e cortava o fim do conteúdo.
    }

    static void AjustarPosicao(Window janela)
    {
        if (janela.WindowState != WindowState.Normal) return;
        var posicao = Posicionar(new Rect(janela.Left, janela.Top, janela.ActualWidth, janela.ActualHeight), SystemParameters.WorkArea);
        (janela.Left, janela.Top) = (posicao.X, posicao.Y);
    }
}
