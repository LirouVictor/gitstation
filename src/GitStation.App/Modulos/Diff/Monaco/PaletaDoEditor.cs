using System.Globalization;
using System.Windows.Media;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Cores de sintaxe, em <c>#RRGGBB</c>. Os tokens são os do Monarch (o realce embutido do Monaco). As opcionais caem numa
/// próxima quando o tema não as define: <see cref="Funcao"/> na anotação, <see cref="Constante"/> no número, <see cref="Chave"/>
/// (JSON) no tipo e <see cref="Colchetes"/> nas cores padrão do Monaco.
/// </summary>
public sealed record SintaxeDoEditor(
    string Comentario, string PalavraChave, string Texto, string Numero, string Tipo, string Anotacao, string Tag, string Atributo, string Delimitador,
    string? Funcao = null, string? Constante = null, string? Chave = null, IReadOnlyList<string>? Colchetes = null);

/// <summary>
/// Força das faixas do diff: opacidade do trecho e da linha (as duas se somam na linha inteira nova ou removida) e a cor
/// das linhas alteradas no conflito.
/// </summary>
public sealed record FaixasDoEditor(byte Trecho, byte Linha, string Alteracao);

/// <summary>
/// Paleta de um tema do editor (diff e conflito), em <c>#RRGGBB</c>. <see cref="Linha"/> é a linha do cursor e o fundo das
/// regiões recolhidas; <see cref="Inserido"/>, <see cref="Removido"/> e <see cref="Modificado"/> viram fundos translúcidos.
/// </summary>
public sealed record PaletaDoEditor(
    bool Claro, string Fundo, string Texto, string Linha, string Selecao, string Numeros, string Borda,
    string Inserido, string Removido, string Modificado, string Aviso, SintaxeDoEditor Sintaxe,
    FaixasDoEditor? FaixasProprias = null)
{
    // Mais opaco no claro: o verde-água e o vermelho somem sobre o branco com a mesma transparência do escuro.
    public FaixasDoEditor Faixas => FaixasProprias ?? (Claro ? new(0x4D, 0x24, "#BF9400") : new(0x40, 0x1F, "#FFCC43"));
}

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
        var (texto, linha) = (p.Faixas.Trecho.ToString("X2", CultureInfo.InvariantCulture), p.Faixas.Linha.ToString("X2", CultureInfo.InvariantCulture));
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
            ["diffEditor.border"] = p.Borda,
            ["scrollbarSlider.activeBackground"] = p.Numeros + "8C",
            ["editor.wordHighlightBackground"] = p.Modificado + (p.Claro ? "26" : "33"),
            ["editor.wordHighlightStrongBackground"] = p.Modificado + (p.Claro ? "33" : "40"),
            ["editor.selectionHighlightBackground"] = p.Selecao + "80",
            ["editorBracketMatch.background"] = p.Modificado + "26",
            ["editorBracketMatch.border"] = p.Modificado + "99",
        };
        if (p.Sintaxe.Colchetes is { Count: > 0 } colchetes)
        {
            for (var i = 0; i < 6; i++) cores[$"editorBracketHighlight.foreground{i + 1}"] = colchetes[i % colchetes.Count];
            cores["editorBracketHighlight.unexpectedBracket.foreground"] = p.Removido;
        }
        var css = new Dictionary<string, string>
        {
            ["--aviso"] = p.Aviso,
            ["--conflito"] = p.Claro ? "#B52A3A" : "#FF5F70",
            ["--alteracao"] = p.Faixas.Alteracao,
            ["--exclusao"] = p.Claro ? "#C65B0A" : "#FF9E4A",
            ["--adicao"] = p.Claro ? "#168150" : "#49C98D",
            ["--escolhido"] = p.Modificado + "29",
            ["--borda"] = p.Borda,
            // Blame: barra de idade (novo = aviso, velho = números), realce do bloco sob o mouse e a dica.
            ["--blame-novo"] = p.Aviso,
            ["--blame-velho"] = p.Numeros,
            ["--blame-sobre"] = p.Modificado + (p.Claro ? "24" : "2E"),
            ["--blame-divisa"] = p.Borda + "66",
            ["--texto"] = p.Texto,
            ["--numeros"] = p.Numeros,
            ["--linha"] = p.Linha,
            ["--painel"] = p.Linha,
        };
        return new(p.Claro ? "vs" : "vs-dark", p.Fundo, Regras(p.Sintaxe), cores, css);
    }

    static RegraMonaco[] Regras(SintaxeDoEditor s)
    {
        static RegraMonaco R(string token, string cor, string estilo = "") => new(token, cor.TrimStart('#'), estilo);
        var funcao = s.Funcao ?? s.Anotacao;
        var constante = s.Constante ?? s.Numero;
        return
        [
            R("comment", s.Comentario, "italic"), R("comment.doc", s.Comentario, "italic"), R("keyword", s.PalavraChave), R("string", s.Texto), R("string.escape", s.Numero),
            R("number", s.Numero), R("regexp", s.Numero), R("type", s.Tipo), R("type.identifier", s.Tipo),
            R("annotation", s.Anotacao), R("predefined", s.Anotacao), R("variable", s.Anotacao), R("tag", s.Tag), R("metatag", s.Tag),
            R("attribute.name", s.Atributo), R("attribute.value", s.Texto), R("delimiter", s.Delimitador), R("operator", s.Delimitador),
            // Depois das gerais: no Monaco a regra mais específica (mais segmentos do token) vence, não a ordem.
            R("function", funcao), R("constant", constante, "bold"), R("string.key.json", s.Chave ?? s.Tipo), R("string.value.json", s.Texto),
            R("keyword.json", constante), R("number.json", s.Numero), R("type.yaml", s.Chave ?? s.Tipo), R("predefined.sql", funcao),
            R("operator.sql", s.PalavraChave), R("metatag.content", s.Atributo), R("delimiter.cdata", s.Comentario),
            R("delimiter.xml", s.Delimitador), R("delimiter.html", s.Delimitador),
            R("attribute.value.xml", s.Texto), R("attribute.value.html", s.Texto),
            R("metatag.xml", s.Tag), R("metatag.html", s.Tag), R("metatag.content.html", s.Atributo),
            R("attribute.value.number.css", s.Numero), R("attribute.value.unit.css", s.Numero), R("attribute.value.hex.css", s.Numero),
            R("attribute.value.number.less", s.Numero), R("attribute.value.unit.less", s.Numero),
            R("keyword.flow.scss", s.PalavraChave), R("meta.scss", s.Anotacao),
            R("operator.scss", s.Delimitador), R("operator.swift", s.Delimitador),
            R("string.sql", s.Texto), R("string.yaml", s.Texto), R("operators.yaml", s.Delimitador),
            R("variable.predefined.php", s.Anotacao), R("variable.predefined.shell", s.Anotacao),
            // Java mantém a cor de hexadecimal herdada do Monaco.
            R("number.hex.bat", s.Numero), R("number.hex.cpp", s.Numero), R("number.hex.cs", s.Numero),
            R("number.hex.go", s.Numero), R("number.hex.js", s.Numero), R("number.hex.kt", s.Numero),
            R("number.hex.php", s.Numero), R("number.hex.ps1", s.Numero), R("number.hex.python", s.Numero),
            R("number.hex.ruby", s.Numero), R("number.hex.scss", s.Numero), R("number.hex.shell", s.Numero),
            R("number.hex.swift", s.Numero), R("number.hex.ts", s.Numero), R("number.hex.vb", s.Numero),
            R("number.hex.yaml", s.Numero),
        ];
    }

    public static string Hex(Color c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
}
