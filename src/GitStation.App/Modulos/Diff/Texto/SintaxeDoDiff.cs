using System.IO;
using System.Windows.Media;
using System.Xml;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;

namespace GitStation.App.Modulos.Diff.Texto;

internal enum TemaDeSintaxe { Automatico, Darcula, Catppuccin }

internal sealed class SintaxeDoDiff(LinhasDoPainel linhas, CoresDiff cores) : DocumentColorizingTransformer, IDisposable
{
    const int LimiteDeCaracteres = 2 * 1024 * 1024;
    static readonly Lazy<IHighlightingDefinition> _java = new(CriarJava);
    readonly Dictionary<Color, Brush> _pinceis = [];
    IReadOnlyList<string>? _fonte;
    IHighlightingDefinition? _definicao;
    DocumentHighlighter? _realce;
    TemaDeSintaxe _tema;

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

    public void Configurar(IReadOnlyList<string> fonte, IHighlightingDefinition? definicao, TemaDeSintaxe tema)
    {
        _tema = tema;
        if (ReferenceEquals(_fonte, fonte) && ReferenceEquals(_definicao, definicao)) return;
        (_fonte, _definicao) = (fonte, definicao);
        _realce?.Dispose();
        _realce = null;
        if (definicao is null || fonte.Count == 0 || fonte.Sum(l => (long)l.Length + 1) > LimiteDeCaracteres) return;
        _realce = new DocumentHighlighter(new TextDocument(string.Join('\n', fonte)), definicao);
    }

    public void Dispose()
    {
        _realce?.Dispose();
        _realce = null;
        _fonte = null;
        _definicao = null;
    }

    internal HighlightedLine? RealcarLinhaOriginal(int linhaDoPainel)
    {
        var numero = linhas.NumeroDe(linhaDoPainel);
        return _realce is { } realce && numero > 0 && numero <= realce.Document.LineCount ? realce.HighlightLine(numero) : null;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (RealcarLinhaOriginal(line.LineNumber) is not { } real) return;
        var escuro = cores.Fundo is SolidColorBrush fundo && (fundo.Color.R + fundo.Color.G + fundo.Color.B) < 3 * 128;
        foreach (var trecho in real.Sections)
        {
            var inicio = line.Offset + Math.Clamp(trecho.Offset - real.DocumentLine.Offset, 0, line.Length);
            var fim = Math.Min(line.EndOffset, inicio + trecho.Length);
            if (fim <= inicio || trecho.Color.Foreground is null) continue;
            var cor = Cor(trecho.Color.Name ?? "", trecho.Color.Foreground.GetColor(null), escuro, _tema);
            if (!_pinceis.TryGetValue(cor, out var pincel))
            {
                var novo = new SolidColorBrush(cor);
                novo.Freeze();
                _pinceis[cor] = pincel = novo;
            }
            ChangeLinePart(inicio, fim, parte => parte.TextRunProperties.SetForegroundBrush(pincel));
        }
    }

    static Color Cor(string categoria, Color? original, bool escuro, TemaDeSintaxe tema)
    {
        var nome = categoria.ToUpperInvariant();
        var grupo = nome.Contains("COMMENT", StringComparison.Ordinal) ? 0
            : nome.Contains("STRING", StringComparison.Ordinal) || nome.Contains("CHAR", StringComparison.Ordinal) ? 1
            : nome.Contains("NUMBER", StringComparison.Ordinal) || nome.Contains("DIGIT", StringComparison.Ordinal) ? 2
            : nome.Contains("KEYWORD", StringComparison.Ordinal) || nome.Contains("CONTROL", StringComparison.Ordinal) ? 3
            : original is { } c && c.G > c.R && c.G > c.B ? 0
            : original is { } v && v.R > v.G + 20 && v.R > v.B + 20 ? 1 : 4;
        var cores = (tema, escuro) switch
        {
            (TemaDeSintaxe.Catppuccin, true) => _catppuccinMocha,
            (TemaDeSintaxe.Catppuccin, false) => _catppuccinLatte,
            (TemaDeSintaxe.Darcula, true) => _darcula,
            (TemaDeSintaxe.Darcula, false) => _darculaClara,
            (_, true) => _escura,
            _ => _clara,
        };
        var hex = cores[grupo];
        return Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
    }

    static readonly int[] _clara = [0x596B53, 0x9A331C, 0x245C80, 0x6335A0, 0x005E80];
    static readonly int[] _escura = [0x9AAE8D, 0xF3B392, 0xA9D4FF, 0xCFACFF, 0x88D9EB];
    static readonly int[] _darcula = [0xA3A799, 0xA8C784, 0x8FC8E9, 0xF2A665, 0xB5C0DC];
    static readonly int[] _darculaClara = [0x6E6255, 0x356524, 0x225989, 0x914200, 0x424A80];
    static readonly int[] _catppuccinMocha = [0xA6ADC8, 0xA6E3A1, 0xFAB387, 0xCBA6F7, 0x89B4FA];
    static readonly int[] _catppuccinLatte = [0x5C6070, 0x35680D, 0x9E4800, 0x7028BE, 0x1D53A3];

    static IHighlightingDefinition CriarJava()
    {
        const string xshd = """
            <SyntaxDefinition name="Java" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="Comment" foreground="#707070"/>
              <Color name="String" foreground="#996030"/>
              <Color name="Number" foreground="#305080"/>
              <Color name="Keyword" foreground="#702070"/>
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
                <Rule color="Number">\b\d+(?:\.\d+)?\b</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var leitor = XmlReader.Create(new StringReader(xshd), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return HighlightingLoader.Load(leitor, HighlightingManager.Instance);
    }
}
