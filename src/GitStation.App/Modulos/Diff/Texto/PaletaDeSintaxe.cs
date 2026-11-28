using System.IO;
using System.Windows.Media;
using System.Xml;
using GitStation.App.Modulos.Diff.Monaco;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace GitStation.App.Modulos.Diff.Texto;

/// <summary>Papel de um trecho realçado.</summary>
internal enum PapelDeSintaxe { Comentario, Texto, Numero, PalavraChave, Outro, Metodo, Tipo }

/// <summary>
/// Realce da prévia do Explorador (AvalonEdit): a linguagem pelo arquivo e o papel de cada trecho, pintado nas cores do tema do
/// editor (<see cref="SintaxeDoEditor"/>), o mesmo do Monaco no diff e no conflito.
/// </summary>
internal static class PaletaDeSintaxe
{
    static readonly Lazy<IHighlightingDefinition> _java = new(CriarJava);

    public static IReadOnlyList<string> Linguagens { get; } = ["Automática", "Texto simples",
        .. HighlightingManager.Instance.HighlightingDefinitions.Select(d => d.Name).Append("Java").Distinct().Order(StringComparer.OrdinalIgnoreCase)];

    public static IHighlightingDefinition? Resolver(string arquivo, string escolha)
    {
        if (escolha == "Texto simples") return null;
        if (escolha == "Java" || (escolha == "Automática" && Path.GetExtension(arquivo).Equals(".java", StringComparison.OrdinalIgnoreCase)))
            return _java.Value;
        return escolha == "Automática"
            ? HighlightingManager.Instance.GetDefinitionByExtension(Path.GetExtension(arquivo))
            : HighlightingManager.Instance.GetDefinition(escolha);
    }

    public static PapelDeSintaxe Papel(string categoria, Color? original)
    {
        var nome = categoria.ToUpperInvariant();
        if (nome.Contains("COMMENT", StringComparison.Ordinal)) return PapelDeSintaxe.Comentario;
        if (nome.Contains("STRING", StringComparison.Ordinal) || nome.Contains("CHAR", StringComparison.Ordinal)) return PapelDeSintaxe.Texto;
        if (nome.Contains("NUMBER", StringComparison.Ordinal) || nome.Contains("DIGIT", StringComparison.Ordinal)) return PapelDeSintaxe.Numero;
        if (nome.Contains("METHOD", StringComparison.Ordinal) || nome.Contains("FUNCTION", StringComparison.Ordinal)) return PapelDeSintaxe.Metodo;
        if (nome.Contains("KEYWORD", StringComparison.Ordinal) || nome.Contains("CONTROL", StringComparison.Ordinal)) return PapelDeSintaxe.PalavraChave;
        if (nome.Contains("TYPE", StringComparison.Ordinal) || nome.Contains("CLASS", StringComparison.Ordinal)) return PapelDeSintaxe.Tipo;
        if (original is { } c && c.G > c.R && c.G > c.B) return PapelDeSintaxe.Comentario;
        return original is { } v && v.R > v.G + 20 && v.R > v.B + 20 ? PapelDeSintaxe.Texto : PapelDeSintaxe.Outro;
    }

    /// <summary>
    /// Cor do papel no tema do editor escolhido na Personalização (o mesmo do Monaco no diff e no conflito). O que o realce não
    /// classifica (<see cref="PapelDeSintaxe.Outro"/>) fica na cor de anotação, como no Monaco.
    /// </summary>
    public static Color Cor(PapelDeSintaxe papel, SintaxeDoEditor s) => Ler(papel switch
    {
        PapelDeSintaxe.Comentario => s.Comentario,
        PapelDeSintaxe.Texto => s.Texto,
        PapelDeSintaxe.Numero => s.Numero,
        PapelDeSintaxe.PalavraChave => s.PalavraChave,
        PapelDeSintaxe.Metodo => s.Funcao ?? s.Anotacao,
        PapelDeSintaxe.Tipo => s.Tipo,
        _ => s.Anotacao,
    });

    /// <summary>Comentário em itálico, como no Monaco.</summary>
    public static bool EmItalico(PapelDeSintaxe papel) => papel == PapelDeSintaxe.Comentario;

    public static Color Ler(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static IHighlightingDefinition CriarJava()
    {
        const string xshd = """
            <SyntaxDefinition name="Java" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="Comment" foreground="#707070"/>
              <Color name="String" foreground="#996030"/>
              <Color name="Number" foreground="#305080"/>
              <Color name="Keyword" foreground="#702070"/>
              <Color name="Annotation" foreground="#808000"/>
              <Color name="MethodCall" foreground="#795E26"/>
              <Color name="Type" foreground="#267F99"/>
              <RuleSet>
                <Span color="Comment"><Begin>//</Begin></Span>
                <Span color="Comment" multiline="true"><Begin>/\*</Begin><End>\*/</End></Span>
                <Span color="String" multiline="true"><Begin>&quot;&quot;&quot;</Begin><End>&quot;&quot;&quot;</End></Span>
                <Span color="String"><Begin>&quot;</Begin><End>&quot;</End><RuleSet><Span begin="\\" end="."/></RuleSet></Span>
                <Span color="String"><Begin>'</Begin><End>'</End><RuleSet><Span begin="\\" end="."/></RuleSet></Span>
                <Keywords color="Keyword">
                  <Word>abstract</Word><Word>assert</Word><Word>boolean</Word><Word>break</Word><Word>byte</Word><Word>case</Word>
                  <Word>catch</Word><Word>char</Word><Word>class</Word><Word>continue</Word><Word>default</Word><Word>do</Word>
                  <Word>double</Word><Word>else</Word><Word>enum</Word><Word>extends</Word><Word>false</Word><Word>final</Word>
                  <Word>finally</Word><Word>float</Word><Word>for</Word><Word>if</Word><Word>implements</Word><Word>import</Word>
                  <Word>instanceof</Word><Word>int</Word><Word>interface</Word><Word>long</Word><Word>new</Word><Word>null</Word>
                  <Word>package</Word><Word>private</Word><Word>protected</Word><Word>public</Word><Word>record</Word><Word>return</Word>
                  <Word>sealed</Word><Word>short</Word><Word>static</Word><Word>super</Word><Word>switch</Word><Word>synchronized</Word>
                  <Word>this</Word><Word>throw</Word><Word>throws</Word><Word>true</Word><Word>try</Word><Word>var</Word>
                  <Word>void</Word><Word>volatile</Word><Word>while</Word><Word>yield</Word>
                </Keywords>
                <Rule color="Annotation">@[A-Za-z_][A-Za-z0-9_.]*</Rule>
                <Rule color="Number">\b\d+(?:\.\d+)?[LlFfDd]?\b</Rule>
                <Rule color="MethodCall">\b[a-z_$][A-Za-z0-9_$]*(?=\s*\()</Rule>
                <Rule color="Type">\b[A-Z][A-Za-z0-9_$]*\b</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var leitor = XmlReader.Create(new StringReader(xshd), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return HighlightingLoader.Load(leitor, HighlightingManager.Instance);
    }
}
