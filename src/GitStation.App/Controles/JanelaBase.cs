using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Animacoes;
using GitStation.App.Icones;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Transicoes;
using Wpf.Ui.Controls;

namespace GitStation.App.Controles;

/// <summary>O que toda janela precisa, injetado de uma vez para as subclasses só repassarem.</summary>
public sealed record ContextoDeJanela(
    IServicoDeTema Tema, Func<PaletaDeComandosViewModel> CriarPaleta, ServicoDeTransicao Transicao, ServicoDeAtalhos Atalhos,
    LembrarJanela? Lembrar = null);

/// <summary>
/// Janela do app. Já traz: barra de título, entrada animada, Ctrl+K (paleta), Ctrl+T (par do tema), Esc
/// (fecha paleta, depois diálogo, depois a janela se <see cref="FechaComEsc"/>) e a dissolução da troca de tema.
/// </summary>
public class JanelaBase : FluentWindow
{
    public static readonly DependencyProperty MostrarMaximizarProperty =
        DependencyProperty.Register(nameof(MostrarMaximizar), typeof(bool), typeof(JanelaBase), new PropertyMetadata(true));

    public static readonly DependencyProperty MostrarMinimizarProperty =
        DependencyProperty.Register(nameof(MostrarMinimizar), typeof(bool), typeof(JanelaBase), new PropertyMetadata(true));

    public static readonly DependencyProperty TituloIntegradoProperty =
        DependencyProperty.Register(nameof(TituloIntegrado), typeof(bool), typeof(JanelaBase), new PropertyMetadata(false));

    readonly ContextoDeJanela _contexto;
    Task _filaDeDialogos = Task.CompletedTask;
    FrameworkElement? _raiz;
    System.Windows.Controls.Image? _transicao;
    ContentDialogHost? _dialogos;
    SnackbarPresenter? _avisos;
    ContentDialog? _dialogoAberto;
    AnimadorDeElemento? _animador;
    bool _saidaConcluida;

    public JanelaBase(ContextoDeJanela contexto)
    {
        _contexto = contexto;
        FecharCommand = new RelayCommand(Close);
        HospedeDeTransicao.SetServico(this, contexto.Transicao);
        SetResourceReference(StyleProperty, "Janela.Base");
        Loaded += (_, _) => { IconeDaJanela.Ligar(this); AnimarEntradaAsync().SemEsperar(); };
        Deactivated += (_, _) => Paleta?.Fechar();
        CabeNaTela.Ligar(this);
    }

    public bool MostrarMaximizar
    {
        get => (bool)GetValue(MostrarMaximizarProperty);
        set => SetValue(MostrarMaximizarProperty, value);
    }

    public bool MostrarMinimizar
    {
        get => (bool)GetValue(MostrarMinimizarProperty);
        set => SetValue(MostrarMinimizarProperty, value);
    }

    /// <summary>
    /// Janelas com barra lateral: o conteúdo sobe até o topo (a lateral encosta na faixa das cores) e a barra de título fica
    /// só com os botões, por cima do conteúdo. A área livre do topo continua movendo a janela (<see cref="ArrasteDoTitulo"/>).
    /// </summary>
    public bool TituloIntegrado
    {
        get => (bool)GetValue(TituloIntegradoProperty);
        set => SetValue(TituloIntegradoProperty, value);
    }

    /// <summary>Janelas de diálogo: Esc fecha a própria janela quando não há paleta nem diálogo abertos.</summary>
    public bool FechaComEsc { get; set; }

    public ICommand FecharCommand { get; }

    public PaletaDeComandos? Paleta { get; private set; }

    internal event Action? DialogoAlterado;

    public ContentDialog? DialogoAberto => _dialogoAberto;

    /// <summary>
    /// Campo sobre o qual a paleta abre (o "Buscar comando" da janela principal). Sem ele, a paleta fica centralizada no topo,
    /// o que na janela principal a deixava deslocada do campo que o usuário clicou.
    /// </summary>
    public FrameworkElement? AncoraDaPaleta { get; set; }

    public virtual void AbrirPaleta()
    {
        if (Paleta is null) return;
        PosicionarPaleta(Paleta, abaixo: false);
        Paleta.Abrir();
    }

    /// <summary>Só a lista de comandos, logo abaixo da âncora (a busca única da janela principal), que continua com o foco.</summary>
    protected void MostrarListaDeComandos()
    {
        if (Paleta is null) return;
        PosicionarPaleta(Paleta, abaixo: true);
        Paleta.MostrarLista();
    }

    // A caixa de busca da paleta cai exatamente sobre a âncora: o recuo é o padding do painel da paleta.
    void PosicionarPaleta(PaletaDeComandos paleta, bool abaixo)
    {
        const double Recuo = 8;
        if (AncoraDaPaleta is not { IsVisible: true } ancora || paleta.Parent is not Grid grade || grade.RowDefinitions.Count < 2)
        {
            (paleta.HorizontalAlignment, paleta.Margin, paleta.Width) = (HorizontalAlignment.Center, new Thickness(0, 8, 0, 0), 640);
            return;
        }

        var origem = ancora.TranslatePoint(new Point(0, 0), grade);
        // Linhas acima da paleta: faixa das cores do logo e barra de título.
        var topoDaLinha = grade.RowDefinitions.Take(Grid.GetRow(paleta)).Sum(l => l.ActualHeight);
        var fim = ancora.TranslatePoint(new Point(ancora.ActualWidth, 0), grade);
        var esquerda = Math.Max(0, origem.X - Recuo);
        paleta.HorizontalAlignment = HorizontalAlignment.Left;
        paleta.Width = Math.Clamp(fim.X + Recuo - esquerda, 0, Math.Max(0, grade.ActualWidth - esquerda));
        var topo = abaixo ? origem.Y + ancora.ActualHeight + 4 - topoDaLinha : origem.Y - topoDaLinha - Recuo;
        paleta.Margin = new Thickness(esquerda, Math.Max(0, topo), 0, 0);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _raiz = (FrameworkElement)GetTemplateChild("PART_Raiz");
        _transicao = (System.Windows.Controls.Image)GetTemplateChild("PART_Transicao");
        _dialogos = (ContentDialogHost)GetTemplateChild("PART_Dialogos");
        _avisos = (SnackbarPresenter)GetTemplateChild("PART_Avisos");
        if (GetTemplateChild("PART_Barra") is TitleBar barra) ArrasteDoTitulo.Ligar(barra, _raiz, () => TituloIntegrado);
        Paleta = (PaletaDeComandos)GetTemplateChild("PART_Paleta");
        Paleta.DataContext = _contexto.CriarPaleta();
    }

    /// <summary>Mostra um diálogo nesta janela. Pedidos simultâneos entram em fila: o host só tem um lugar.</summary>
    public async Task<ContentDialogResult> MostrarDialogoAsync(Func<ContentDialogHost, ContentDialog> criar)
    {
        var anterior = _filaDeDialogos;
        var fim = new TaskCompletionSource();
        _filaDeDialogos = fim.Task;
        await anterior;
        try
        {
            _dialogoAberto = criar(_dialogos!);
            DialogoAlterado?.Invoke();
            return await _dialogoAberto.ShowAsync();
        }
        finally
        {
            _dialogoAberto = null;
            DialogoAlterado?.Invoke();
            fim.SetResult();
        }
    }

    protected virtual SnackbarPresenter? ApresentadorDeAvisos => _avisos;

    public void Avisar(string titulo, string mensagem, ControlAppearance aparencia = ControlAppearance.Secondary) =>
        new Snackbar(ApresentadorDeAvisos!) { Title = titulo, Content = mensagem, Appearance = aparencia, Timeout = TimeSpan.FromSeconds(4) }.Show();

    /// <summary>Cobre a janela com a imagem de como ela está, antes de os recursos mudarem.</summary>
    public void CongelarParaTransicao()
    {
        if (_raiz is not { ActualWidth: > 0, ActualHeight: > 0 } || _transicao is null) return;
        var dpi = VisualTreeHelper.GetDpi(_raiz);
        var imagem = new RenderTargetBitmap(
            (int)Math.Ceiling(_raiz.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(_raiz.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(_raiz);
        imagem.Freeze();
        _transicao.BeginAnimation(OpacityProperty, null);
        _transicao.Opacity = 1;
        _transicao.Source = imagem;
        _transicao.Visibility = Visibility.Visible;
    }

    /// <summary>Dissolve a imagem por tempo, revelando as cores novas por baixo.</summary>
    public void DissolverTransicao()
    {
        if (_transicao is not { Source: not null } camada) return;
        var dissolver = new DoubleAnimation(1, 0, Animacao.Lenta) { EasingFunction = Animacao.Suave };
        dissolver.Completed += (_, _) =>
        {
            camada.Visibility = Visibility.Collapsed;
            camada.Source = null;
        };
        camada.BeginAnimation(OpacityProperty, dissolver);
    }

    // O WebView2 oferece os aceleradores ao WPF antes de enviá-los ao editor. Os comandos globais não devem consumi-los.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (PermiteAtalhoGlobal(e.OriginalSource) && _contexto.Atalhos.Tratar(e)) e.Handled = true;
    }

    internal static bool PermiteAtalhoGlobal(object origem) => origem is not Microsoft.Web.WebView2.Wpf.WebView2;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape && TratarEsc()) e.Handled = true;
    }

    // Clique fora fecha a paleta e segue para onde foi dado (não há camada engolindo o clique).
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (Paleta is { Aberta: true } paleta && !paleta.Contem(e.OriginalSource as DependencyObject) && !NaAncora(e.OriginalSource as DependencyObject)) paleta.Fechar();
    }

    bool NaAncora(DependencyObject? elemento) =>
        AncoraDaPaleta is { } ancora && elemento is Visual or System.Windows.Media.Media3D.Visual3D && (ancora == elemento || ancora.IsAncestorOf(elemento));

    bool TratarEsc()
    {
        if (Paleta is { Aberta: true } paleta)
        {
            paleta.Fechar();
            return true;
        }

        if (_dialogoAberto is { } dialogo)
        {
            dialogo.Hide(ContentDialogResult.None);
            return true;
        }

        if (!FechaComEsc) return false;
        Close();
        return true;
    }

    /// <summary>Verdadeiro desde o pedido de fechar até a janela sumir; quem reabre o mesmo id deve criar outra.</summary>
    public bool Fechando { get; private set; }

    internal bool TransferirFocoAoFechar { get; set; }

    /// <summary>Gancho para vetar o fechamento (ex.: alterações não salvas). Roda antes da animação de saída.</summary>
    protected virtual bool PodeFechar() => true;

    /// <summary>Quantas vezes a janela pediu ao Windows para ser redesenhada inteira depois da entrada.</summary>
    internal int RedesenhosCompletos { get; private set; }

    async Task AnimarEntradaAsync()
    {
        if (_raiz is null) return;
        _raiz.RenderTransformOrigin = new Point(0.5, 0.5);
        _animador ??= _contexto.Transicao.CriarAnimador(_raiz);
        await ServicoDeTransicao.EntrarAsync(_animador);
        // Os quadros da entrada (com BitmapCache e a janela recém-criada, enquanto a tela ainda carrega dados) às vezes não
        // chegam à tela: o fundo e a barra ficavam transparentes e só o que mudava depois (ou ficava sob o mouse) aparecia.
        // Um WM_PAINT da janela inteira faz o WPF redesenhar tudo uma vez, quando a fila da tela esvaziar.
        _ = Dispatcher.InvokeAsync(RedesenharTudo, DispatcherPriority.Background);
    }

    void RedesenharTudo()
    {
        if (Fechando || !IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        const uint Invalidar = 0x0001, ComFilhas = 0x0080, Quadro = 0x0400; // RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_FRAME
        if (handle != IntPtr.Zero && RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, Invalidar | ComFilhas | Quadro)) RedesenhosCompletos++;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RedrawWindow(IntPtr janela, IntPtr retangulo, IntPtr regiao, uint flags);

    // Depois do XAML (tamanho e mínimos já definidos) e antes de mostrar: a posição salva entra no lugar do padrão da janela.
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        PosicaoLembrada = _contexto.Lembrar?.Ligar(this, GetType().Name) == true;
    }

    /// <summary>Abriu na posição de quando foi fechada (<see cref="LembrarJanela"/>): não centraliza na dona.</summary>
    public bool PosicaoLembrada { get; private set; }

    // O fechamento real só acontece quando a saída termina; a janela fica visível até lá. Outro Close() no meio é ignorado.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (_saidaConcluida)
        {
            ServicoDeJanelas.PrepararFechamentoVisual(this, TransferirFocoAoFechar);
            return;
        }
        if (Fechando) { e.Cancel = true; return; }
        if (!PodeFechar()) { e.Cancel = true; return; }
        if (_animador is null || _contexto.Transicao.Nivel == NivelDeMovimento.Nenhum || !IsVisible
            || Application.Current?.Dispatcher.HasShutdownStarted != false)
        {
            ServicoDeJanelas.PrepararFechamentoVisual(this, TransferirFocoAoFechar);
            return;
        }

        e.Cancel = true;
        Fechando = true;
        FecharAnimadoAsync().SemEsperar();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Inicializacao.DevolucaoDeMemoria.AgendarAposFechar();
    }

    async Task FecharAnimadoAsync()
    {
        await ServicoDeTransicao.SairAsync(_animador!);
        _saidaConcluida = true;
        Close();
    }
}
