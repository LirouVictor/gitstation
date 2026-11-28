using System.Windows;
using System.Windows.Media;
using GitStation.App.Modulos.Diff.Monaco;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace GitStation.App.Modulos.Diff.Texto;

/// <summary>
/// Pinta os trechos de uma linha realçada na cor do papel, no tema do editor (comentário em itálico, como no Monaco). O estilo
/// de cada cor da definição fica em cache, para não refazer o papel a cada trecho de cada linha nova.
/// </summary>
internal sealed class AplicadorDeRealce
{
    readonly Dictionary<HighlightingColor, (Brush Pincel, bool Italico)> _estilos = [];
    readonly Dictionary<Typeface, Typeface> _italicos = [];
    SintaxeDoEditor? _estiloDe;

    public void Aplicar(Action<int, int, Action<VisualLineElement>> mudar, DocumentLine line, HighlightedLine real, SintaxeDoEditor sintaxe)
    {
        if (!ReferenceEquals(_estiloDe, sintaxe))
        {
            _estilos.Clear();
            _estiloDe = sintaxe;
        }
        foreach (var trecho in real.Sections)
        {
            var inicio = line.Offset + Math.Clamp(trecho.Offset - real.DocumentLine.Offset, 0, line.Length);
            var fim = Math.Min(line.EndOffset, inicio + trecho.Length);
            if (fim <= inicio || trecho.Color.Foreground is null) continue;
            var (pincel, italico) = Estilo(trecho.Color, sintaxe);
            mudar(inicio, fim, parte =>
            {
                parte.TextRunProperties.SetForegroundBrush(pincel);
                if (italico) parte.TextRunProperties.SetTypeface(Italico(parte.TextRunProperties.Typeface));
            });
        }
    }

    (Brush Pincel, bool Italico) Estilo(HighlightingColor cor, SintaxeDoEditor sintaxe)
    {
        if (_estilos.TryGetValue(cor, out var pronto)) return pronto;
        var papel = PaletaDeSintaxe.Papel(cor.Name ?? "", cor.Foreground!.GetColor(null));
        var pincel = new SolidColorBrush(PaletaDeSintaxe.Cor(papel, sintaxe));
        pincel.Freeze();
        return _estilos[cor] = (pincel, PaletaDeSintaxe.EmItalico(papel));
    }

    Typeface Italico(Typeface atual)
    {
        if (_italicos.TryGetValue(atual, out var pronto)) return pronto;
        return _italicos[atual] = new Typeface(atual.FontFamily, FontStyles.Italic, atual.Weight, atual.Stretch);
    }
}

/// <summary>Realce para um editor comum (a prévia do Explorador): o documento do próprio editor é o arquivo.</summary>
internal sealed class RealceDeArquivo(IHighlightingDefinition definicao, TextDocument documento, SintaxeDoEditor sintaxe) : DocumentColorizingTransformer, IDisposable
{
    readonly DocumentHighlighter _realce = new(documento, definicao);
    readonly AplicadorDeRealce _aplicador = new();

    /// <summary>Cores da sintaxe; ao trocar (tema do editor mudou), quem usa redesenha o editor.</summary>
    public SintaxeDoEditor Sintaxe { get; set; } = sintaxe;

    public void Dispose() => _realce.Dispose();

    protected override void ColorizeLine(DocumentLine line) =>
        _aplicador.Aplicar(ChangeLinePart, line, _realce.HighlightLine(line.LineNumber), Sintaxe);
}
