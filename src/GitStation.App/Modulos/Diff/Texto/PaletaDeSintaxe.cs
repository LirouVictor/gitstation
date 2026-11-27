using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace GitStation.App.Modulos.Diff.Texto;

internal enum TemaDeSintaxe { Automatico, Darcula, Catppuccin }

/// <summary>Papel de um trecho realçado. A ordem é o índice nas paletas abaixo.</summary>
internal enum PapelDeSintaxe { Comentario, Texto, Numero, PalavraChave, Outro, Metodo, Tipo }

/// <summary>
/// Cores e peso da sintaxe, iguais no diff e na prévia do Explorador. "Automática" usa as cores do tema do app (o destaque
/// escolhido nas palavras-chave), para o código combinar com o resto da tela; Darcula e Catppuccin são paletas fixas.
/// Palavras-chave saem em negrito, como nas IDEs.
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

    public static bool EmNegrito(PapelDeSintaxe papel) => papel == PapelDeSintaxe.PalavraChave;

    public static Color Cor(PapelDeSintaxe papel, bool escuro, TemaDeSintaxe tema)
    {
        if (tema == TemaDeSintaxe.Automatico && DoTemaDoApp(papel) is { } doApp) return doApp;
        var cores = (tema, escuro) switch
        {
            (TemaDeSintaxe.Catppuccin, true) => _catppuccinMocha,
            (TemaDeSintaxe.Catppuccin, false) => _catppuccinLatte,
            (TemaDeSintaxe.Darcula, true) => _darcula,
            (TemaDeSintaxe.Darcula, false) => _darculaClara,
            (_, true) => _escura,
            _ => _clara,
        };
        var hex = cores[(int)papel];
        return Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
    }

    // As cores do tema em uso (tokens Tema.*.Cor). Fora do app (modo --diff avulso) não há tokens e valem as paletas fixas.
    static Color? DoTemaDoApp(PapelDeSintaxe papel)
    {
        var chave = papel switch
        {
            PapelDeSintaxe.Comentario => "Tema.TextoFraco.Cor",
            PapelDeSintaxe.Texto => "Tema.Verde.Cor",
            PapelDeSintaxe.Numero => "Tema.Laranja.Cor",
            PapelDeSintaxe.PalavraChave => "Tema.Destaque.Cor",
            PapelDeSintaxe.Metodo => "Tema.Azul.Cor",
            PapelDeSintaxe.Tipo => "Tema.Amarelo.Cor",
            _ => null,
        };
        return chave is not null && Application.Current?.TryFindResource(chave) is Color cor ? cor : null;
    }

    // Comentário, texto, número, palavra-chave, outro, método, tipo.
    static readonly int[] _clara = [0x596B53, 0x9A331C, 0x245C80, 0x6335A0, 0x005E80, 0x795E26, 0x267F99];
    static readonly int[] _escura = [0x9AAE8D, 0xF3B392, 0xA9D4FF, 0xCFACFF, 0x88D9EB, 0xDCDCAA, 0x4EC9B0];
    static readonly int[] _darcula = [0xA3A799, 0xA8C784, 0x8FC8E9, 0xF2A665, 0xB5C0DC, 0xFFC66D, 0xA9B7C6];
    static readonly int[] _darculaClara = [0x6E6255, 0x356524, 0x225989, 0x914200, 0x424A80, 0x00627A, 0x1F3A68];
    static readonly int[] _catppuccinMocha = [0xA6ADC8, 0xA6E3A1, 0xFAB387, 0xCBA6F7, 0x89B4FA, 0x89DCEB, 0xF9E2AF];
    static readonly int[] _catppuccinLatte = [0x5C6070, 0x35680D, 0x9E4800, 0x7028BE, 0x1D53A3, 0x04748C, 0x8A5A00];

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
