using System.Windows.Media;

namespace GitStation.App.Tema;

/// <summary>
/// Paletas de base, na ordem de <see cref="PapelDeCor"/> (linhas: superfícies, textos, destaque e estados, botões e grade,
/// desabilitados, grupos, console e, quando há, lateral e cores do logo).
/// <see cref="Escura"/> e <see cref="Clara"/> são as do logo (laranja principal, azul secundário, neutros puxados para o azul-marinho).
/// <see cref="NeutraEscura"/> e <see cref="NeutraClara"/> vêm do Git Manager antigo e servem de base para os temas tingidos e privados.
/// </summary>
public static class PaletasBase
{
    public static IReadOnlyList<Color> Escura { get; } = Ler(
    [
        "#0B1220", "#121B2E", "#1C2741", "#101829", "#25324C",
        "#E1E7F2", "#95A1B8", "#F8FAFE",
        "#F0561C", "#FF6A2E", "#2CC9B5", "#F2B705", "#F08A3C", "#F06464", "#5B95FF",
        "#17213A", "#19243B", "#23314D", "#1A2640", "#1E3358", "#24314A", "#172139", "#1C3462",
        "#141D30", "#56627A", "#46536B",
        "#5B95FE", "#A57AF0", "#2CC9B4", "#FF7A45", "#152037",
        "#000000", "#D6DCE8", "#1B2335", "#263049",
        "#0D1526", "#E1E7F3", "#95A1B9", "#121B2F", "#25324D", "#152038", "#1C3463",
        "#4D8DFF", "#A57AF1", "#4D8DFE", "#A57AEF",
    ]);

    /// <summary>Lateral azul-marinho com texto claro; o centro fica claro.</summary>
    public static IReadOnlyList<Color> Clara { get; } = Ler(
    [
        "#F2F4F8", "#FDFDFE", "#E5EAF2", "#E9EDF4", "#D3DAE5",
        "#16203A", "#5B677E", "#0B1226",
        "#E03C00", "#F04B0E", "#0B857B", "#A87400", "#B4530A", "#C62828", "#0046AF",
        "#F6F8FB", "#E4E9F0", "#D6DEE9", "#DCE3EE", "#D6E3F8", "#DAE1EB", "#E8ECF2", "#D9E6FB",
        "#ECEFF4", "#A0A9B8", "#B9C2CF",
        "#1F5FD0", "#733BB5", "#02A39F", "#D9480F", "#EEF3FC",
        "#000000", "#D6DBE6", "#1A2238", "#27314A",
        "#0E1A33", "#E8EDF7", "#9EABC6", "#16264A", "#26385F", "#1E3159", "#2A3F6B",
        "#0046AF", "#733BB4", "#4D8DFF", "#A57AF0",
    ]);

    public static IReadOnlyList<Color> NeutraEscura { get; } = Ler(
    [
        "#1E1F22", "#2B2D30", "#36393D", "#252629", "#43464A",
        "#DFE1E5", "#95989D", "#FAFBFC",
        "#3574F0", "#4B86F7", "#5FB878", "#E6B450", "#E68C46", "#E85C5C", "#6EA8FE",
        "#2C2E32", "#26282B", "#42464B", "#2E3034", "#323A4B", "#3C3F44", "#34363A", "#2E436E",
        "#282A2D", "#5F6267", "#505358",
        "#6EA8FD", "#B48CFA", "#5FC8A0", "#F0A06E", "#313439",
        "#17181A", "#D6D9DE", "#242629", "#34373C",
    ]);

    public static IReadOnlyList<Color> NeutraClara { get; } = Ler(
    [
        "#F3F4F7", "#FEFEFE", "#E1E5EC", "#E8EBF0", "#CDD1D8",
        "#24272D", "#696F79", "#0F1218",
        "#2563EB", "#3B76F5", "#1E8C46", "#B07600", "#C85C14", "#CD3232", "#1E64D2",
        "#F6F7FA", "#E2E5EB", "#D2D8E2", "#DBE0E8", "#D0DEF8", "#D6DBE3", "#E4E7EC", "#CFE0FC",
        "#ECEEF2", "#A5AAB2", "#BEC3CB",
        "#1E64D3", "#7846C8", "#148C64", "#C86428", "#EDF1F8",
        "#17181A", "#D6D9DE", "#242629", "#34373C",
    ]);

    public static IReadOnlyList<Color> AzulEscura { get; } = Ler(
    [
        "#0D1421", "#141E30", "#1E2B42", "#0F1828", "#2C3C56",
        "#DCE6F2", "#8092AC", "#F8FBFF",
        "#006AFF", "#128AFF", "#50C88C", "#EBB950", "#EB9146", "#EE6064", "#3CC8FF",
        "#182439", "#162134", "#263754", "#1A2840", "#0A3C70", "#243450", "#1E2C42", "#08407A",
        "#1A2436", "#54647C", "#42526C",
        "#3CC8FE", "#968CFF", "#46D7BE", "#F5A56E", "#1A273D",
        "#0A101C", "#D6DEEA", "#162032", "#223048",
    ]);

    public static IReadOnlyList<Color> AzulClara { get; } = Ler(
    [
        "#F0F5FB", "#FEFEFE", "#DEE9F6", "#E5EEFA", "#C6D5E8",
        "#182438", "#5E6E86", "#081224",
        "#0062FF", "#0080FF", "#198C50", "#B07600", "#C85C14", "#CD323C", "#0070E6",
        "#F5F9FE", "#DFE9F7", "#CDDDF3", "#D5E4F8", "#C8E9FD", "#CFDEF2", "#E1EAF5", "#C8E6FF",
        "#E9EFF7", "#9EABBE", "#B8C5D7",
        "#0070E7", "#6E50DC", "#00918C", "#C86428", "#E9F3FE",
        "#0A101C", "#D6DEEA", "#162032", "#223048",
    ]);

    static Color[] Ler(string[] hex) => [.. hex.Select(h => (Color)ColorConverter.ConvertFromString(h))];
}
