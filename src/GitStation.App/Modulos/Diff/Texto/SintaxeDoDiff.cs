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
internal sealed class SintaxeDoDiff(LinhasDoPainel linhas, CoresDiff cores, Action? pronto = null) : DocumentColorizingTransformer, IDisposable
{
    const int LimiteDeCaracteres = 2 * 1024 * 1024;
    readonly AplicadorDeRealce _aplicador = new();
    IReadOnlyList<string>? _fonte;
    IHighlightingDefinition? _definicao;
    DocumentHighlighter? _realce;
    HighlightedLine[]? _linhasProntas;
    int _geracao;
    TemaDeSintaxe _tema;

    public static IReadOnlyList<string> Linguagens => PaletaDeSintaxe.Linguagens;

    public static IHighlightingDefinition? Resolver(string arquivo, string escolha) => PaletaDeSintaxe.Resolver(arquivo, escolha);

    public void Configurar(IReadOnlyList<string> fonte, IHighlightingDefinition? definicao, TemaDeSintaxe tema)
    {
        _tema = tema;
        if (ReferenceEquals(_fonte, fonte) && ReferenceEquals(_definicao, definicao)) return;
        (_fonte, _definicao) = (fonte, definicao);
        _geracao++;
        _linhasProntas = null;
        _realce?.Dispose();
        _realce = null;
        if (definicao is null || fonte.Count == 0 || fonte.Sum(l => (long)l.Length + 1) > LimiteDeCaracteres) return;
        if (fonte.Count >= 512)
        {
            _ = PrepararAsync(fonte, definicao, _geracao);
            return;
        }
        _realce = new DocumentHighlighter(new TextDocument(string.Join('\n', fonte)), definicao);
    }

    async Task PrepararAsync(IReadOnlyList<string> fonte, IHighlightingDefinition definicao, int geracao)
    {
        var proprietaria = Thread.CurrentThread;
        var resultado = await Task.Run(() =>
        {
            var documento = new TextDocument(string.Join('\n', fonte));
            var linhas = new HighlightedLine[documento.LineCount];
            using (var realce = new DocumentHighlighter(documento, definicao))
            {
                for (var i = 0; i < linhas.Length; i++)
                {
                    if (Volatile.Read(ref _geracao) != geracao) return null;
                    linhas[i] = realce.HighlightLine(i + 1);
                }
            }
            documento.SetOwnerThread(proprietaria);
            return linhas;
        });
        if (geracao != _geracao) return;
        _linhasProntas = resultado;
        pronto?.Invoke();
    }

    public void LimparCores() => _aplicador.Limpar();

    public void Dispose()
    {
        _geracao++;
        _linhasProntas = null;
        _realce?.Dispose();
        _realce = null;
        _fonte = null;
        _definicao = null;
    }

    internal HighlightedLine? RealcarLinhaOriginal(int linhaDoPainel)
    {
        var numero = linhas.NumeroDe(linhaDoPainel);
        if (_linhasProntas is { } prontas && numero > 0 && numero <= prontas.Length) return prontas[numero - 1];
        return _realce is { } realce && numero > 0 && numero <= realce.Document.LineCount ? realce.HighlightLine(numero) : null;
    }

    /// <summary>
    /// Sem cores enquanto a rolagem é rápida demais para ler: as linhas com sintaxe viram vários trechos de texto, e
    /// formatá-los custava cerca de dois terços de cada quadro quando uma tela inteira de linhas novas entra de uma vez.
    /// </summary>
    public bool Adiada { get; set; }

    protected override void ColorizeLine(DocumentLine line)
    {
        if (Adiada || RealcarLinhaOriginal(line.LineNumber) is not { } real) return;
        _aplicador.Aplicar(ChangeLinePart, line, real, AplicadorDeRealce.Escuro(cores.Fundo), _tema);
    }
}

/// <summary>
/// Pinta os trechos de uma linha realçada: cor por papel e negrito nas palavras-chave. O estilo de cada cor da definição
/// fica em cache, para não refazer o papel nem procurar a cor do tema nos recursos a cada trecho de cada linha nova.
/// </summary>
internal sealed class AplicadorDeRealce
{
    readonly Dictionary<Color, Brush> _pinceis = [];
    readonly Dictionary<HighlightingColor, (Brush Pincel, bool Negrito)> _estilos = [];
    readonly Dictionary<Typeface, Typeface> _negritos = [];
    (bool Escuro, TemaDeSintaxe Tema)? _estiloDe;

    public static bool Escuro(Brush? fundo) => fundo is SolidColorBrush f && (f.Color.R + f.Color.G + f.Color.B) < 3 * 128;

    /// <summary>Esquece as cores resolvidas: o tema do app (e com ele o destaque) mudou.</summary>
    public void Limpar()
    {
        _estilos.Clear();
        _pinceis.Clear();
    }

    public void Aplicar(Action<int, int, Action<VisualLineElement>> mudar, DocumentLine line, HighlightedLine real, bool escuro, TemaDeSintaxe tema)
    {
        if (_estiloDe != (escuro, tema))
        {
            _estilos.Clear();
            _estiloDe = (escuro, tema);
        }
        foreach (var trecho in real.Sections)
        {
            var inicio = line.Offset + Math.Clamp(trecho.Offset - real.DocumentLine.Offset, 0, line.Length);
            var fim = Math.Min(line.EndOffset, inicio + trecho.Length);
            if (fim <= inicio || trecho.Color.Foreground is null) continue;
            var (pincel, negrito) = Estilo(trecho.Color, escuro, tema);
            mudar(inicio, fim, parte =>
            {
                parte.TextRunProperties.SetForegroundBrush(pincel);
                if (negrito) parte.TextRunProperties.SetTypeface(Negrito(parte.TextRunProperties.Typeface));
            });
        }
    }

    (Brush Pincel, bool Negrito) Estilo(HighlightingColor cor, bool escuro, TemaDeSintaxe tema)
    {
        if (_estilos.TryGetValue(cor, out var pronto)) return pronto;
        var papel = PaletaDeSintaxe.Papel(cor.Name ?? "", cor.Foreground!.GetColor(null));
        return _estilos[cor] = (Pincel(PaletaDeSintaxe.Cor(papel, escuro, tema)), PaletaDeSintaxe.EmNegrito(papel));
    }

    Typeface Negrito(Typeface atual)
    {
        if (_negritos.TryGetValue(atual, out var pronto)) return pronto;
        return _negritos[atual] = new Typeface(atual.FontFamily, atual.Style, FontWeights.Bold, atual.Stretch);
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
