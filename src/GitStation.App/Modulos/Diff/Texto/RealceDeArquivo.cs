using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace GitStation.App.Modulos.Diff.Texto;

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
