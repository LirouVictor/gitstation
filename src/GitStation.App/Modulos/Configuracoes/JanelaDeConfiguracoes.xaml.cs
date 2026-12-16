using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GitStation.App.Animacoes;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Tema;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.Personalizacao;
using GitStation.Core.Interacao;
using GitStation.Core.Transicoes;
using Microsoft.Win32;

namespace GitStation.App.Modulos.Configuracoes;

/// <summary>Só liga eventos da tela (troca de seção, caixas de arquivo, PasswordBox) ao <see cref="ConfiguracoesViewModel"/>.</summary>
public partial class JanelaDeConfiguracoes : JanelaBase, IJanelaComParametro
{
    // Identificadores das seções (ConfiguracoesViewModel.Secoes); o título exibido vem dos Textos.
    public const string ConfigurarDiffExterno = "git.diff-externo";
    public const string SecaoAparencia = "aparencia";
    public const string SecaoRegrasDeCheckout = "checkout";
    public const string SecaoAtualizacoes = "atualizacoes";
    public const string SecaoProjetos = "projetos";
    public const string SecaoGrupos = "grupos";
    public const string SecaoTransferencia = "transferencia";
    public const string Id = "config.janela";


    readonly FrameworkElement[] _paineis;
    int _atual = -1;
    readonly SobreViewModel _atualizacoes;
    readonly PainelDeProjetos _projetos;
    readonly PainelDeGrupos _grupos;
    readonly ConfiguracoesViewModel _modelo;
    readonly ServicoDeTransicao _transicao;

    public JanelaDeConfiguracoes(ContextoDeJanela contexto, ConfiguracoesViewModel vm, IconesViewModel icones,
        SobreViewModel atualizacoes, PainelDeProjetos projetos, PainelDeGrupos grupos, PainelTransferencia transferencia) : base(contexto)
    {
        _atualizacoes = atualizacoes;
        _projetos = projetos;
        _grupos = grupos;
        _modelo = vm;
        _transicao = contexto.Transicao;
        DataContext = vm;
        InitializeComponent();
        if (Inicializacao.JanelaWebView.Necessario(Diff.Monaco.AmbienteMonaco.VersaoDoRuntime))
            WebViewAusente.Visibility = Visibility.Visible;
        PainelAtualizacoes.DataContext = atualizacoes;
        PainelProjetos.Content = projetos;
        PainelGrupos.Content = grupos;
        PainelTransferenciaConteudo.Content = transferencia;
        Icones.DataContext = icones;
        // Na ordem de ConfiguracoesViewModel.Secoes.
        _paineis = [Painel1, Painel2, Painel4, Painel5, PainelAtalhos, PainelIcones, PainelProjetos, PainelGrupos, PainelAtualizacoes, PainelSsh, PainelCheckout, PainelTransferenciaConteudo];
        foreach (var painel in _paineis) painel.RenderTransform = new TranslateTransform();
        string[] titulos = ["Git", Textos.Ler("Caminhos"), Textos.Ler("ProtecaoBranches"), Textos.Ler("AparenciaInterface"),
            Textos.Ler("Atalhos"), Textos.Ler("Icones"), Textos.Ler("Projetos"), Textos.Ler("Grupos"), Textos.Ler("Atualizacoes"),
            "SSH", Textos.Ler("RegrasCheckout"), Textos.Ler("ImportacaoExportacao")];
        Navegacao.ItemsSource = ConfiguracoesViewModel.Secoes.Zip(titulos, (id, titulo) => new Secao(id, titulo)).ToArray();
        Navegacao.SelectedIndex = 0;
        Closed += (_, _) => vm.Aparencia.Desligar();
    }

    public void Receber(object? parametro)
    {
        if (parametro is ConfigurarDiffExterno)
        {
            Navegacao.SelectedValue = "git";
            _modelo.Diff = _modelo.Diffs.Single(d => d.Id == Core.Configuracoes.FerramentasDeDiff.Personalizada);
            Dispatcher.InvokeAsync(() => CaminhoDoDiff.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }
        if (parametro is string secao && ConfiguracoesViewModel.Secoes.Contains(secao)) Navegacao.SelectedValue = secao;
        if (parametro is AcaoDeCadastro cadastro)
        {
            Navegacao.SelectedValue = SecaoProjetos;
            _ = Dispatcher.InvokeAsync(() => (cadastro == AcaoDeCadastro.Adicionar ? _projetos.AdicionarAsync() : _projetos.ClonarAsync()).SemEsperar());
        }
        if (parametro is PedidoDeAtualizacao pedido)
        {
            Navegacao.SelectedValue = SecaoAtualizacoes;
            (pedido.Versao is { } versao ? _atualizacoes.InstalarVersaoAsync(versao) : _atualizacoes.VerificarAsync()).SemEsperar();
        }
    }

    sealed record Secao(string Id, string Titulo);

    void AoMudarSecao(object sender, SelectionChangedEventArgs e) => Mostrar(Navegacao.SelectedIndex);

    // Troca por tempo (ease-out) só em opacidade e deslocamento: nada de layout por quadro.
    void Mostrar(int indice)
    {
        if (indice < 0 || indice == _atual) return;
        var animar = _atual >= 0 && IsLoaded;
        if (_atual >= 0) _paineis[_atual].Visibility = Visibility.Collapsed;
        _atual = indice;
        var painel = _paineis[indice];
        if (painel == PainelGrupos) _grupos.Atualizar();
        if (painel == PainelCheckout) _modelo.AtualizarDestinosDeCheckout();
        if (painel == PainelProjetos) _projetos.Recarregar();
        painel.Visibility = Visibility.Visible;
        var editaPersonalizacao = painel == Painel5 || painel == PainelAtalhos;
        var editaConfiguracoes = painel == Painel1 || painel == Painel2 || painel == Painel4
            || painel == Painel5 || painel == PainelSsh || painel == PainelCheckout;
        EstadoDaPersonalizacao.Visibility = DesfazerPersonalizacao.Visibility = editaPersonalizacao
            ? Visibility.Visible : Visibility.Collapsed;
        EstadoDosIcones.Visibility = painel == PainelIcones ? Visibility.Visible : Visibility.Collapsed;
        EstadoManual.Visibility = DescartarConfig.Visibility = SalvarConfig.Visibility = editaConfiguracoes
            ? Visibility.Visible : Visibility.Collapsed;
        var nivel = _transicao.Nivel;
        if (!animar || nivel == NivelDeMovimento.Nenhum) return;
        painel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Animacao.Media) { EasingFunction = Animacao.Entrada });
        if (nivel == NivelDeMovimento.Completo)
            ((TranslateTransform)painel.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(10, 0, Animacao.Media) { EasingFunction = Animacao.Entrada });
    }

    protected override bool PodeFechar()
    {
        if (!_atualizacoes.PermiteFechar || _projetos.Ocupado || _grupos.Ocupado) return false;
        if (!_grupos.TemEdicaoPendente)
            return !_modelo.TemAlteracoesPendentes || MessageBox.Show(this, Textos.Ler("ConfigFecharSemSalvar"),
                Textos.Ler("ConfigPendentes"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        Receber(SecaoGrupos);
        _grupos.AvisarEdicaoPendente();
        return false;
    }


    void AoEscolherPlink(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = Textos.Ler("ConfigEscolhaPlink"), Filter = "Plink (plink.exe)|plink.exe" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).ExecutavelPlink = caixa.FileName;
    }

    void AoEscolherPpk(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = Textos.Ler("ConfigEscolhaChave"), Filter = Textos.Ler("ConfigFiltroChave") };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).ChavePpk = caixa.FileName;
    }

    async void AoInstalarWebView(object sender, RoutedEventArgs e)
    {
        InstalarWebView.IsEnabled = false;
        SituacaoWebView.Text = Textos.Ler("WebViewInstalando");
        using var fechamento = new CancellationTokenSource();
        void Cancelar(object? origem, EventArgs args) => fechamento.Cancel();
        Closed += Cancelar;
        try
        {
            await Inicializacao.InstaladorWebView.InstalarAsync(fechamento.Token);
            var ausente = Inicializacao.JanelaWebView.Necessario(Diff.Monaco.AmbienteMonaco.VersaoDoRuntime);
            SituacaoWebView.Text = Textos.Ler(ausente ? "WebViewFalha" : "WebViewInstalado");
            if (!ausente) InstalarWebView.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            SituacaoWebView.Text = Textos.Ler("WebViewFalha") + " " + ex.Message;
        }
        finally
        {
            Closed -= Cancelar;
            InstalarWebView.IsEnabled = true;
        }
    }

    void AoEscolherDiff(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = Textos.Ler("ConfigExeDiff"), Filter = $"{Textos.Ler("ConfigExecutaveis")} (*.exe)|*.exe" };
        if (caixa.ShowDialog(this) == true) _modelo.ExecutavelDiff = caixa.FileName;
    }

    void AoEscolherEditor(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = Textos.Ler("ConfigEscolhaEditor"), Filter = $"{Textos.Ler("ConfigExecutaveis")} (*.exe)|*.exe" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).EditorDasPastas = caixa.FileName;
    }

}
