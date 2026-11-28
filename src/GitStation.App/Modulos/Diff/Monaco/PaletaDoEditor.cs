using System.Globalization;
using System.Windows.Media;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Cores de sintaxe, em <c>#RRGGBB</c>. Os tokens são os do Monarch (o realce embutido do Monaco).</summary>
public sealed record SintaxeDoEditor(
    string Comentario, string PalavraChave, string Texto, string Numero, string Tipo, string Anotacao, string Tag, string Atributo, string Delimitador);

/// <summary>
/// Paleta de um tema do editor (diff e conflito), em <c>#RRGGBB</c>. <see cref="Linha"/> é a linha do cursor e o fundo das
/// regiões recolhidas; <see cref="Inserido"/>, <see cref="Removido"/> e <see cref="Modificado"/> viram fundos translúcidos.
/// </summary>
public sealed record PaletaDoEditor(
    bool Claro, string Fundo, string Texto, string Linha, string Selecao, string Numeros, string Borda,
    string Inserido, string Removido, string Modificado, string Aviso, SintaxeDoEditor Sintaxe);

/// <summary>Regra de token do Monaco: a cor vai sem o "#".</summary>
public sealed record RegraMonaco(string Token, string Foreground, string FontStyle = "");

/// <summary>O que a ponte manda ao <c>diff.js</c> (<c>defineTheme</c>) mais as variáveis de CSS da página.</summary>
public sealed record TemaMonaco(string Base, string Fundo, IReadOnlyList<RegraMonaco> Regras,
    IReadOnlyDictionary<string, string> Cores, IReadOnlyDictionary<string, string> Css);

public static class MontadorDoTemaMonaco
{
    /// <summary>Chaves que todo tema define: sem elas o Monaco herda o vs/vs-dark e o tema escolhido fica pela metade.</summary>
    public static IReadOnlyList<string> CoresMinimas { get; } =
    [
        "editor.background", "editor.foreground", "editor.selectionBackground", "editorLineNumber.foreground",
        "diffEditor.insertedTextBackground", "diffEditor.removedTextBackground",
        "diffEditor.insertedLineBackground", "diffEditor.removedLineBackground",
    ];

    public static TemaMonaco Montar(PaletaDoEditor p)
    {
        // Mais opaco no claro: o verde-água e o vermelho somem sobre o branco com a mesma transparência do escuro.
        var (texto, linha) = p.Claro ? ("4D", "24") : ("40", "1F");
        var cores = new Dictionary<string, string>
        {
            ["editor.background"] = p.Fundo,
            ["editor.foreground"] = p.Texto,
            ["editorGutter.background"] = p.Fundo,
            ["editor.lineHighlightBackground"] = p.Linha,
            ["editor.lineHighlightBorder"] = p.Linha,
            ["editor.selectionBackground"] = p.Selecao,
            ["editor.inactiveSelectionBackground"] = p.Selecao + "99",
            ["editorLineNumber.foreground"] = p.Numeros,
            ["editorLineNumber.activeForeground"] = p.Texto,
            ["editorCursor.foreground"] = p.Texto,
            ["editorWidget.background"] = p.Linha,
            ["editorWidget.border"] = p.Borda,
            ["editorIndentGuide.background1"] = p.Borda,
            ["editorCodeLens.foreground"] = p.Numeros,
            ["editorOverviewRuler.border"] = p.Borda,
            ["scrollbarSlider.background"] = p.Numeros + "40",
            ["scrollbarSlider.hoverBackground"] = p.Numeros + "66",
            ["diffEditor.insertedTextBackground"] = p.Inserido + texto,
            ["diffEditor.removedTextBackground"] = p.Removido + texto,
            ["diffEditor.insertedLineBackground"] = p.Inserido + linha,
            ["diffEditor.removedLineBackground"] = p.Removido + linha,
            ["diffEditorGutter.insertedLineBackground"] = p.Inserido + "33",
            ["diffEditorGutter.removedLineBackground"] = p.Removido + "33",
            ["diffEditorOverview.insertedForeground"] = p.Inserido + "B3",
            ["diffEditorOverview.removedForeground"] = p.Removido + "B3",
            ["diffEditor.diagonalFill"] = p.Borda + "80",
            ["diffEditor.unchangedRegionBackground"] = p.Linha,
            ["diffEditor.unchangedRegionForeground"] = p.Numeros,
            ["diffEditor.move.border"] = p.Modificado + "99",
            ["diffEditor.moveActive.border"] = p.Modificado,
        };
        var css = new Dictionary<string, string>
        {
            ["--aviso"] = p.Aviso,
            ["--conflito"] = p.Aviso + "47",
            ["--conflito-lado"] = p.Aviso + "2E",
            ["--escolhido"] = p.Modificado + "29",
            ["--borda"] = p.Borda,
        };
        return new(p.Claro ? "vs" : "vs-dark", p.Fundo, Regras(p.Sintaxe), cores, css);
    }

    static RegraMonaco[] Regras(SintaxeDoEditor s)
    {
        static RegraMonaco R(string token, string cor, string estilo = "") => new(token, cor.TrimStart('#'), estilo);
        return
        [
            R("comment", s.Comentario, "italic"), R("keyword", s.PalavraChave), R("string", s.Texto), R("string.escape", s.Numero),
            R("number", s.Numero), R("constant", s.Numero), R("regexp", s.Numero), R("type", s.Tipo), R("type.identifier", s.Tipo),
            R("annotation", s.Anotacao), R("predefined", s.Anotacao), R("variable", s.Anotacao), R("tag", s.Tag), R("metatag", s.Tag),
            R("attribute.name", s.Atributo), R("attribute.value", s.Texto), R("delimiter", s.Delimitador), R("operator", s.Delimitador),
        ];
    }

    public static string Hex(Color c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
}
