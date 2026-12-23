using System.Windows.Media;

namespace GitStation.App.Tema;

/// <summary>
/// Paletas de base, na ordem de <see cref="PapelDeCor"/> (linhas: superfícies, textos, destaque e estados, botões e grade,
/// desabilitados, grupos, console e, quando há, lateral e cores do logo).
/// <see cref="Escura"/> e <see cref="Clara"/> são as do logo (laranja principal, azul secundário, neutros puxados para o azul-marinho).
/// <see cref="NeutraEscura"/> e <see cref="NeutraClara"/> vêm da versão anterior e servem de base para as famílias de cor e os temas privados.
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

    public static IReadOnlyList<Color> SolarizedEscura { get; } = Ler(
    [
        "#002B36", "#073642", "#15434D", "#0B303B", "#30515A",
        "#E5E6D9", "#B2C8CA", "#FDF6E3",
        "#F0561C", "#FF6A2E", "#42CFB2", "#F2BE4B", "#FF995A", "#FF7775", "#71B7F5",
        "#0D3B46", "#164551", "#235662", "#194A54", "#285968", "#214D57", "#113D48", "#245564",
        "#103843", "#6F8C90", "#56777D",
        "#70B4F0", "#BA9AF4", "#40CBB5", "#FF8756", "#12444F",
        "#000000", "#D5E1DF", "#14343D", "#234851",
        "#00232D", "#EEE8D5", "#ADC4C5", "#062F39", "#214650", "#133F4A", "#214F5D",
        "#4D8DFF", "#A57AF0", "#4D8DFE", "#A57AEF",
    ]);

    public static IReadOnlyList<Color> SolarizedClara { get; } = Ler(
    [
        "#F1EFED", "#F7F4F1", "#E7E3DE", "#EDEAE6", "#D4CEC8",
        "#16203A", "#515B70", "#0B1226",
        "#E03C00", "#F04B0E", "#0B857B", "#A87400", "#B4530A", "#C62828", "#0046AF",
        "#FBF9F6", "#EFE9E2", "#E5DACF", "#EBE3DB", "#F3D6C1", "#E6DDD4", "#ECE6E0", "#F6DCC8",
        "#F0ECE8", "#958E88", "#BDB5AD",
        "#1F5FD0", "#733BB5", "#02A39F", "#D9480F", "#F2E9E0",
        "#000000", "#D6DBE6", "#1A2238", "#27314A",
        "#1C2433", "#F2EFEA", "#BABFC9", "#273142", "#384254", "#303C50", "#3C4B62",
        "#0046AF", "#733BB4", "#4D8DFF", "#A57AF0",
    ]);

    /// <summary>Marrom, creme e mostarda. Alterado em pêssego e erro rosado, para não se confundirem com o destaque mostarda.</summary>
    public static IReadOnlyList<Color> CafeEscura { get; } = Ler(
    [
        "#211710", "#120D0A", "#2C2018", "#1A120D", "#46372A",
        "#F2E3C6", "#BFA988", "#FBF3E2",
        "#D8A840", "#E6BA58", "#8FC27C", "#FFC08F", "#F47C48", "#F26D85", "#86B0F0",
        "#1C1410", "#2B2018", "#3B2C20", "#2A1E15", "#4B3423", "#3A2C20", "#241A13", "#4D3524",
        "#1A130E", "#7D6A55", "#725A47",
        "#86B0EF", "#B99AF2", "#8FC27B", "#F0915F", "#1E1610",
        "#000000", "#E6D8BE", "#251B14", "#352719",
        "#1A120E", "#F2E3C5", "#BFA987", "#120D0B", "#46372B", "#1E1611", "#4D3525",
        "#4D8DFF", "#A57AF0", "#4D8DFE", "#A57AEF",
        "#1A1508",
    ]);

    /// <summary>O par claro: creme no centro e a lateral marrom do Café escuro.</summary>
    public static IReadOnlyList<Color> CafeClara { get; } = Ler(
    [
        "#F6EEDF", "#FCF8F0", "#EADFCB", "#F0E7D6", "#D8C9AF",
        "#2E2118", "#6B5844", "#1C130D",
        "#936600", "#A27200", "#4C7A33", "#A3541F", "#C93400", "#B81F4F", "#2B5FA8",
        "#F8F2E6", "#EBE0CC", "#DDCDB0", "#E3D6BE", "#EACF9F", "#DFD1B8", "#ECE2CF", "#EFD9AF",
        "#F1E8D8", "#A39378", "#BFAF94",
        "#2C5FA8", "#7340B0", "#4D7A33", "#B9501C", "#F5EBD8",
        "#000000", "#E6D8BE", "#241A13", "#352719",
        "#211710", "#F2E3C6", "#BFA988", "#2C2018", "#46372A", "#372A1F", "#4D3524",
        "#1F57B8", "#733BB5", "#4D8DFF", "#A57AF0",
        "#FFFFFF",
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

    static Color[] Ler(string[] hex) => [.. hex.Select(h => (Color)ColorConverter.ConvertFromString(h))];
}
