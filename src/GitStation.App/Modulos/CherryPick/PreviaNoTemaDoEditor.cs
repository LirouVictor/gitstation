using System.Windows.Controls;
using System.Windows.Media;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// A prévia de arquivo do Explorador (AvalonEdit) no mesmo tema e na mesma fonte do Monaco do diff e do conflito: fundo, texto,
/// números de linha, seleção, linha atual, família, tamanho e ligaduras. Acompanha a Personalização com a janela aberta.
/// </summary>
internal sealed class PreviaNoTemaDoEditor
{
    readonly TextEditor _editor;
    readonly Border _moldura;
    readonly ServicoDoTemaDoEditor? _servico;
    readonly Ligaduras _ligaduras = new();
    int _zoom;

    public PreviaNoTemaDoEditor(TextEditor editor, Border moldura, ServicoDoTemaDoEditor? servico)
    {
        (_editor, _moldura, _servico) = (editor, moldura, servico);
        editor.TextArea.TextView.LineTransformers.Add(_ligaduras);
        if (servico is not null) servico.Mudou += AoMudar;
        Aplicar();
    }

    /// <summary>O tema ou a fonte mudou e a prévia já foi repintada: quem tem realce troca as cores dele.</summary>
    public event Action? Mudou;

    public SintaxeDoEditor Sintaxe => Paleta.Sintaxe;

    PaletaDoEditor Paleta => _servico?.Paleta()
        ?? TemasDoEditor.Buscar(null).Paleta(new CatalogoDeTemas().BuscarOuPadrao(CatalogoDeTemas.IdEscuro));

    FonteDoEditor Fonte => _servico?.Fonte ?? FonteDoEditor.De(new PreferenciasDeAparencia());

    public void AlterarZoom(int passo)
    {
        var tamanho = Fonte.Tamanho;
        _zoom = passo == 0 ? 0 : Math.Clamp(tamanho + _zoom + passo, FonteDoEditor.TamanhoMinimo, FonteDoEditor.TamanhoMaximo) - tamanho;
        _editor.FontSize = tamanho + _zoom;
    }

    public void Desligar()
    {
        if (_servico is not null) _servico.Mudou -= AoMudar;
    }

    void AoMudar()
    {
        Aplicar();
        Mudou?.Invoke();
        _editor.TextArea.TextView.Redraw();
    }

    void Aplicar()
    {
        var p = Paleta;
        _moldura.Background = Pincel(p.Fundo);
        _editor.Foreground = Pincel(p.Texto);
        _editor.LineNumbersForeground = Pincel(p.Numeros);
        _editor.TextArea.SelectionBrush = Pincel(p.Selecao, 0xCC);
        _editor.TextArea.SelectionForeground = null;
        _editor.TextArea.Caret.CaretBrush = Pincel(p.Texto);
        var fonte = Fonte;
        _editor.FontFamily = new FontFamily(string.Join(", ", fonte.ComAlternativas()));
        _editor.FontSize = Math.Clamp(fonte.Tamanho + _zoom, FonteDoEditor.TamanhoMinimo, FonteDoEditor.TamanhoMaximo);
        _ligaduras.Ligadas = fonte.Ligaduras;
    }

    static SolidColorBrush Pincel(string hex, byte alfa = 0xFF)
    {
        var cor = (Color)ColorConverter.ConvertFromString(hex);
        var pincel = new SolidColorBrush(Color.FromArgb(alfa, cor.R, cor.G, cor.B));
        pincel.Freeze();
        return pincel;
    }

    /// <summary>
    /// O WPF liga as ligaduras padrão e as contextuais (as de Fira Code e JetBrains Mono) por conta própria: sem isto, a prévia
    /// mostraria ligaduras mesmo com a opção desligada.
    /// </summary>
    sealed class Ligaduras : IVisualLineTransformer
    {
        static readonly Tipografia _ligadas = new(true);
        static readonly Tipografia _desligadas = new(false);

        public bool Ligadas { get; set; }

        public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements)
        {
            var tipografia = Ligadas ? _ligadas : _desligadas;
            foreach (var elemento in elements) elemento.TextRunProperties.SetTypographyProperties(tipografia);
        }
    }

    sealed class Tipografia(bool ligadas) : DefaultTextRunTypographyProperties
    {
        public override bool StandardLigatures => ligadas;

        public override bool ContextualLigatures => ligadas;

        public override bool ContextualAlternates => ligadas;
    }
}
