using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace GitStation.App.Modulos.Diff.Texto;

/// <summary>
/// Realce do diff: o texto do painel tem linhas de preenchimento, então o realce roda sobre o arquivo original e cada
/// linha do painel pega a linha original correspondente. Cores e negrito vêm da <see cref="PaletaDeSintaxe"/>.
/// </summary>
internal sealed class SintaxeDoDiff(LinhasDoPainel linhas, CoresDiff cores) : DocumentColorizingTransformer, IDisposable
{
    const int LimiteDeCaracteres = 2 * 1024 * 1024;
    readonly AplicadorDeRealce _aplicador = new();
    IReadOnlyList<string>? _fonte;
    IHighlightingDefinition? _definicao;
    DocumentHighlighter? _realce;
    TemaDeSintaxe _tema;

    public static IReadOnlyList<string> Linguagens => PaletaDeSintaxe.Linguagens;

    public static IHighlightingDefinition? Resolver(string arquivo, string escolha) => PaletaDeSintaxe.Resolver(arquivo, escolha);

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
        _aplicador.Aplicar(ChangeLinePart, line, real, AplicadorDeRealce.Escuro(cores.Fundo), _tema);
    }
}

/// <summary>Pinta os trechos de uma linha realçada: cor por papel e negrito nas palavras-chave. Os pincéis ficam em cache.</summary>
internal sealed class AplicadorDeRealce
{
    readonly Dictionary<Color, Brush> _pinceis = [];

    public static bool Escuro(Brush? fundo) => fundo is SolidColorBrush f && (f.Color.R + f.Color.G + f.Color.B) < 3 * 128;

    public void Aplicar(Action<int, int, Action<VisualLineElement>> mudar, DocumentLine line, HighlightedLine real, bool escuro, TemaDeSintaxe tema)
    {
        foreach (var trecho in real.Sections)
        {
            var inicio = line.Offset + Math.Clamp(trecho.Offset - real.DocumentLine.Offset, 0, line.Length);
            var fim = Math.Min(line.EndOffset, inicio + trecho.Length);
            if (fim <= inicio || trecho.Color.Foreground is null) continue;
            var papel = PaletaDeSintaxe.Papel(trecho.Color.Name ?? "", trecho.Color.Foreground.GetColor(null));
            var pincel = Pincel(PaletaDeSintaxe.Cor(papel, escuro, tema));
            var negrito = PaletaDeSintaxe.EmNegrito(papel);
            mudar(inicio, fim, parte =>
            {
                parte.TextRunProperties.SetForegroundBrush(pincel);
                if (!negrito) return;
                var atual = parte.TextRunProperties.Typeface;
                parte.TextRunProperties.SetTypeface(new Typeface(atual.FontFamily, atual.Style, FontWeights.Bold, atual.Stretch));
            });
        }
    }

    Brush Pincel(Color cor)
    {
        if (_pinceis.TryGetValue(cor, out var pincel)) return pincel;
        var novo = new SolidColorBrush(cor);
        novo.Freeze();
        return _pinceis[cor] = novo;
    }
}

/// <summary>Realce para um editor comum (a prévia do Explorador): o documento do próprio editor é o arquivo.</summary>
internal sealed class RealceDeArquivo(IHighlightingDefinition definicao, TextDocument documento) : DocumentColorizingTransformer, IDisposable
{
    readonly DocumentHighlighter _realce = new(documento, definicao);
    readonly AplicadorDeRealce _aplicador = new();

    public bool Escuro { get; set; }

    public void Dispose() => _realce.Dispose();

    protected override void ColorizeLine(DocumentLine line) =>
        _aplicador.Aplicar(ChangeLinePart, line, _realce.HighlightLine(line.LineNumber), Escuro, TemaDeSintaxe.Automatico);
}
