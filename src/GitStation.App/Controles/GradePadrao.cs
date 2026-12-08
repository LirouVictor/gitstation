using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace GitStation.App.Controles;

/// <summary>
/// DataGrid padrão (estilo em Superficies.xaml): virtualizada, com hover e estado vazio. O estado vazio entra
/// por cima da área de linhas sem copiar o template do WPF UI: o cabeçalho continua visível.
/// </summary>
public sealed class GradePadrao : DataGrid
{
    public static readonly DependencyProperty TituloVazioProperty =
        DependencyProperty.Register(nameof(TituloVazio), typeof(string), typeof(GradePadrao), new PropertyMetadata(null));

    public static readonly DependencyProperty DescricaoVaziaProperty =
        DependencyProperty.Register(nameof(DescricaoVazia), typeof(string), typeof(GradePadrao));

    // O padrão vem do idioma da interface; a tela que define TituloVazio no XAML sobrepõe.
    public GradePadrao()
    {
        SetCurrentValue(TituloVazioProperty, Localizacao.Textos.Ler("GradeNenhumItem"));
        // Uma grade que nasce escondida (aba, painel recolhido) sÃ³ monta o template quando aparece: tenta de novo nessa hora.
        Loaded += (_, _) => PreencherCantoDoCabecalho();
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(PreencherCantoDoCabecalho, System.Windows.Threading.DispatcherPriority.Loaded); };
    }

    public string TituloVazio
    {
        get => (string)GetValue(TituloVazioProperty);
        set => SetValue(TituloVazioProperty, value);
    }

    public string? DescricaoVazia
    {
        get => (string?)GetValue(DescricaoVaziaProperty);
        set => SetValue(DescricaoVaziaProperty, value);
    }

    internal PreferenciasDeColunas? LayoutDasColunas { get; set; }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("border") is not Border { Child: { } conteudo } borda) return;

        var vazio = new EstadoVazio { Margin = new Thickness(0, 36, 0, 0), IsHitTestVisible = false };
        vazio.SetBinding(EstadoVazio.TituloProperty, new Binding(nameof(TituloVazio)) { Source = this });
        vazio.SetBinding(EstadoVazio.DescricaoProperty, new Binding(nameof(DescricaoVazia)) { Source = this });
        vazio.SetBinding(VisibilityProperty, new Binding(nameof(HasItems)) { Source = this, Converter = new SemItensParaVisivel() });

        borda.Child = null;
        var area = new Grid();
        area.Children.Add(conteudo);
        area.Children.Add(vazio);
        borda.Child = area;
    }

    /// <summary>
    /// O template do WPF UI deixa vazio o canto acima da barra de rolagem vertical: o cabeçalho parecia terminar antes da grade.
    /// O cabeçalho passa a ocupar também a coluna da barra: o cabeçalho de preenchimento (o que fica atrás e depois das colunas) vai
    /// até a borda, com a mesma cor, altura e cantos. Uma faixa à parte não servia: o fundo é translúcido e o preenchimento fica atrás
    /// dos cabeçalhos (duas camadas), e os cantos arredondados dele deixavam um dente. A largura das colunas em estrela vem da área
    /// das linhas, não do cabeçalho, e não muda.
    /// </summary>
    void PreencherCantoDoCabecalho()
    {
        if (Visuais.Descendentes(this).OfType<System.Windows.Controls.Primitives.DataGridColumnHeadersPresenter>().FirstOrDefault() is not { } cabecalho
            || System.Windows.Media.VisualTreeHelper.GetParent(cabecalho) is not Grid grade) return;
        var ate = grade.ColumnDefinitions.Count - Grid.GetColumn(cabecalho);
        if (ate > Grid.GetColumnSpan(cabecalho)) Grid.SetColumnSpan(cabecalho, ate);
    }

    sealed class SemItensParaVisivel : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
