using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GitStation.App.Controles;

/// <summary>
/// Coluna de data com largura fixa: a largura que cabe no português ("28/12/2026 22:58") corta o inglês ("12/28/2026 10:58 PM").
/// Mede a data mais larga no formato e na língua da grade e alarga a coluna (e o mínimo dela) quando não cabe.
/// </summary>
public static class LarguraDeData
{
    /// <summary>Espaço da célula além do texto (margens do estilo da grade).</summary>
    public const double Folga = 24;

    // Dia e mês com dois dígitos e hora da tarde: o "PM" e a hora de dois dígitos são o pior caso em en-US.
    static readonly DateTime _maisLarga = new(2026, 12, 28, 22, 58, 58, DateTimeKind.Local);

    public static double Medir(string formato, CultureInfo cultura, Typeface fonte, double tamanho, double pixelsPorDip) =>
        new FormattedText(_maisLarga.ToString(formato, cultura), cultura, FlowDirection.LeftToRight, fonte, tamanho, Brushes.Black, pixelsPorDip)
            .WidthIncludingTrailingWhitespace;

    public static void Ajustar(DataGrid grade, DataGridColumn coluna, string formato)
    {
        var cultura = grade.Language.GetSpecificCulture();
        var fonte = new Typeface(grade.FontFamily, grade.FontStyle, grade.FontWeight, grade.FontStretch);
        var largura = Math.Ceiling(Medir(formato, cultura, fonte, grade.FontSize, VisualTreeHelper.GetDpi(grade).PixelsPerDip)) + Folga;
        if (coluna.MinWidth < largura) coluna.MinWidth = largura;
        if (coluna.Width.IsAbsolute && coluna.Width.Value < largura) coluna.Width = new DataGridLength(largura);
    }
}
