using System.Windows.Media;
using GitStation.App.Tema;
using static GitStation.App.Modulos.Diff.Monaco.MontadorDoTemaMonaco;
using static GitStation.App.Tema.PapelDeCor;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Um tema do editor. <see cref="SegueOApp"/>: a paleta sai do tema do app (muda com claro/escuro e com a família).</summary>
public sealed record TemaDoEditor(string Id, string Nome, bool SegueOApp, Func<DefinicaoDeTema, PaletaDoEditor> Paleta);

/// <summary>
/// Temas do Monaco no diff e no conflito. "GitStation" (padrão) usa o fundo e o painel do tema do app e as cores do logo;
/// "Acompanhar o app" põe as cores de sintaxe do VS Code sobre o fundo do app. Os outros são paletas públicas, fixas:
/// valem iguais com o app claro ou escuro.
/// </summary>
public static class TemasDoEditor
{
    public const string IdPadrao = "gitstation";

    public static IReadOnlyList<TemaDoEditor> Todos { get; } =
    [
        new(IdPadrao, Textos.Ler("TemaEditorGitStation"), true, GitStation),
        new("acompanhar", Textos.Ler("TemaEditorAcompanhar"), true, VsCode),
        // Os mesmos fundos do tema Café do app, com sintaxe própria. É escolha à parte: vale com qualquer tema do app.
        Fixo("cafe-claro", Textos.Ler("TemaCafeClaro"), new(true, "#FCF8F0", "#2E2118", "#F5EBD8", "#EFD9AF", "#5F4D3B", "#D8C9AF", "#4C7A33", "#B81F4F", "#2B5FA8", "#A3541F",
            new("#625040", "#962F0C", "#35561F", "#852350", "#1D5062", "#643474", "#962F0C", "#643474", "#2E2118",
                Funcao: "#634400", Constante: "#8A2434", Chave: "#1D5062", Colchetes: ["#634400", "#643474", "#1D5062", "#35561F", "#962F0C"]),
            new(0x24, 0x1A, "#BF9400"))),
        Fixo("cafe-escuro", Textos.Ler("TemaCafeEscuro"), new(false, "#120D0A", "#F2E3C6", "#1E1610", "#4D3524", "#BFA988", "#46372A", "#7FB069", "#F26D85", "#86B0F0", "#FFC08F",
            new("#B39E7E", "#F0936D", "#A9C47F", "#DFA3BC", "#8FB9C4", "#C6A5D0", "#F0936D", "#C6A5D0", "#F2E3C6",
                Funcao: "#E6BA58", Constante: "#EE9F96", Chave: "#8FB9C4", Colchetes: ["#E6BA58", "#C6A5D0", "#8FB9C4", "#A9C47F", "#F0936D"]),
            new(0x26, 0x1A, "#7D5A1C"))),
        Fixo("dracula", "Dracula", new(false, "#282A36", "#F8F8F2", "#343746", "#44475A", "#6272A4", "#44475A", "#50FA7B", "#FF5555", "#8BE9FD", "#F1FA8C",
            new("#6272A4", "#FF79C6", "#F1FA8C", "#BD93F9", "#8BE9FD", "#50FA7B", "#FF79C6", "#50FA7B", "#F8F8F2"))),
        Fixo("catppuccin-latte", "Catppuccin Latte", new(true, "#EFF1F5", "#4C4F69", "#E6E9EF", "#CCD0DA", "#8C8FA1", "#BCC0CC", "#40A02B", "#D20F39", "#1E66F5", "#DF8E1D",
            new("#7C7F93", "#8839EF", "#40A02B", "#FE640B", "#DF8E1D", "#1E66F5", "#8839EF", "#179299", "#7C7F93"))),
        Fixo("catppuccin-frappe", "Catppuccin Frappé", new(false, "#303446", "#C6D0F5", "#3B3F52", "#51576D", "#838BA7", "#414559", "#A6D189", "#E78284", "#8CAAEE", "#E5C890",
            new("#949CBB", "#CA9EE6", "#A6D189", "#EF9F76", "#E5C890", "#8CAAEE", "#CA9EE6", "#81C8BE", "#949CBB"))),
        Fixo("catppuccin-macchiato", "Catppuccin Macchiato", new(false, "#24273A", "#CAD3F5", "#2E3247", "#494D64", "#8087A2", "#363A4F", "#A6DA95", "#ED8796", "#8AADF4", "#EED49F",
            new("#939AB7", "#C6A0F6", "#A6DA95", "#F5A97F", "#EED49F", "#8AADF4", "#C6A0F6", "#8BD5CA", "#939AB7"))),
        Fixo("catppuccin-mocha", "Catppuccin Mocha", new(false, "#1E1E2E", "#CDD6F4", "#2A2B3C", "#45475A", "#7F849C", "#313244", "#A6E3A1", "#F38BA8", "#89B4FA", "#F9E2AF",
            new("#9399B2", "#CBA6F7", "#A6E3A1", "#FAB387", "#F9E2AF", "#89B4FA", "#CBA6F7", "#94E2D5", "#9399B2"))),
        Fixo("one-dark", "One Dark", new(false, "#282C34", "#ABB2BF", "#2C313C", "#3E4451", "#636D83", "#3B4048", "#98C379", "#E06C75", "#61AFEF", "#E5C07B",
            new("#7F848E", "#C678DD", "#98C379", "#D19A66", "#E5C07B", "#61AFEF", "#E06C75", "#D19A66", "#ABB2BF"))),
        Fixo("github-claro", Textos.Ler("TemaEditorGitHubClaro"), new(true, "#FFFFFF", "#1F2328", "#F6F8FA", "#B6E3FF", "#6E7781", "#D0D7DE", "#1A7F37", "#CF222E", "#0969DA", "#9A6700",
            new("#6E7781", "#CF222E", "#0A3069", "#0550AE", "#953800", "#8250DF", "#116329", "#0550AE", "#1F2328"))),
        Fixo("github-escuro", Textos.Ler("TemaEditorGitHubEscuro"), new(false, "#0D1117", "#E6EDF3", "#161B22", "#264F78", "#6E7681", "#30363D", "#3FB950", "#F85149", "#58A6FF", "#D29922",
            new("#8B949E", "#FF7B72", "#A5D6FF", "#79C0FF", "#FFA657", "#D2A8FF", "#7EE787", "#79C0FF", "#E6EDF3"))),
        Fixo("solarized-claro", Textos.Ler("TemaEditorSolarizedClaro"), new(true, "#FDF6E3", "#586E75", "#EEE8D5", "#E3DCC6", "#93A1A1", "#E0D9C4", "#859900", "#DC322F", "#268BD2", "#B58900",
            new("#93A1A1", "#859900", "#2AA198", "#D33682", "#B58900", "#268BD2", "#268BD2", "#93A1A1", "#586E75"))),
        Fixo("solarized-escuro", Textos.Ler("TemaEditorSolarizedEscuro"), new(false, "#002B36", "#839496", "#073642", "#0E4A58", "#586E75", "#0A3D4A", "#859900", "#DC322F", "#268BD2", "#B58900",
            new("#586E75", "#859900", "#2AA198", "#D33682", "#B58900", "#268BD2", "#268BD2", "#93A1A1", "#839496"))),
        Fixo("monokai", "Monokai", new(false, "#272822", "#F8F8F2", "#3E3D32", "#49483E", "#90908A", "#3B3A32", "#A6E22E", "#F92672", "#66D9EF", "#E6DB74",
            new("#75715E", "#F92672", "#E6DB74", "#AE81FF", "#66D9EF", "#A6E22E", "#F92672", "#A6E22E", "#F8F8F2"))),
    ];

    /// <summary>O tema pedido; id vazio ou que não existe mais vale o GitStation.</summary>
    public static TemaDoEditor Buscar(string? id) => Todos.FirstOrDefault(t => t.Id == id) ?? Todos[0];

    static TemaDoEditor Fixo(string id, string nome, PaletaDoEditor paleta) => new(id, nome, false, _ => paleta);

    /// <summary>
    /// Fundo e painel do tema do app; inserções no verde-água do logo, remoções no vermelho do tema, modificações no azul;
    /// sintaxe nas cores do logo (laranja, azul, roxo, amarelo e ciano), escurecidas no claro para ler sobre o painel.
    /// Palavra-chave e tag em laranja, tipo e chave de JSON/YAML em azul, texto em ciano, número em amarelo, anotação e atributo
    /// de XML em roxo; método em azul-céu e constante em rosa (fora do logo, para não repetir), comentário em itálico e mais
    /// apagado que o texto fraco; colchetes por nível nas cinco cores do logo.
    /// </summary>
    static PaletaDoEditor GitStation(DefinicaoDeTema t)
    {
        var comentario = Apagado(t[TextoFraco], t[Painel]);
        var texto = Hex(t[PapelDeCor.Texto]);
        var sintaxe = t.Escuro
            ? new SintaxeDoEditor(comentario, "#FF7A45", "#2CC9B4", "#FDBC02", "#6FA3FF", "#B794F6", "#FF7A45", "#B794F6", texto,
                Funcao: "#7DD3FC", Constante: "#F79BC4", Chave: "#6FA3FF", Colchetes: ["#FDBC02", "#B794F6", "#6FA3FF", "#2CC9B4", "#FF7A45"])
            : new SintaxeDoEditor(comentario, "#C43C00", "#00706C", "#8A6400", "#0046AF", "#733BB5", "#C43C00", "#733BB5", texto,
                Funcao: "#005F8F", Constante: "#B0245F", Chave: "#0046AF", Colchetes: ["#8A6400", "#733BB5", "#0046AF", "#00706C", "#C43C00"]);
        return new(!t.Escuro, Hex(t[Painel]), texto, Hex(t[GradeHover]), Hex(t[GradeSel]), Hex(t[TextoFraco]), Hex(t[Borda]),
            t.Escuro ? "#02B7B3" : "#02A39F", Hex(t[Vermelho]), Hex(t[MarcaAzul]), Hex(t[Amarelo]), sintaxe);
    }

    /// <summary>Mistura a cor no fundo enquanto o contraste fica acima de 4,6 (o mínimo de texto é 4,5).</summary>
    internal static string Apagado(Color cor, Color fundo)
    {
        var melhor = cor;
        for (var fator = 0.05; fator <= 0.6; fator += 0.05)
        {
            var tentativa = Misturar(cor, fundo, fator);
            if (Contraste.Razao(tentativa, fundo) < 4.6) break;
            melhor = tentativa;
        }
        return Hex(melhor);
    }

    static Color Misturar(Color a, Color b, double fator) => Color.FromRgb(
        (byte)Math.Round(a.R + ((b.R - a.R) * fator)), (byte)Math.Round(a.G + ((b.G - a.G) * fator)), (byte)Math.Round(a.B + ((b.B - a.B) * fator)));

    /// <summary>Cores do Dark+ e do Light+ do VS Code (o padrão do Monaco) sobre o fundo do app.</summary>
    static PaletaDoEditor VsCode(DefinicaoDeTema t) => new(
        !t.Escuro, Hex(t[Fundo]), Hex(t[PapelDeCor.Texto]), Hex(t[GradeHover]), t.Escuro ? "#264F78" : "#ADD6FF", Hex(t[TextoFraco]), Hex(t[Borda]),
        t.Escuro ? "#9CCC2C" : "#9BB955", "#FF0000", t.Escuro ? "#569CD6" : "#0451A5", Hex(t[Amarelo]),
        t.Escuro
            ? new("#6A9955", "#569CD6", "#CE9178", "#B5CEA8", "#4EC9B0", "#DCDCAA", "#569CD6", "#9CDCFE", "#D4D4D4")
            : new("#008000", "#0000FF", "#A31515", "#098658", "#267F99", "#795E26", "#800000", "#E50000", "#000000"));
}
