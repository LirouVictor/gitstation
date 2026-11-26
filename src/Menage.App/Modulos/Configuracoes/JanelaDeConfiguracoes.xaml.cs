using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Menage.App.Controles;
using Menage.App.Tema;
using Menage.App.Modulos.Instalacoes;
using Menage.Core.Interacao;
using Microsoft.Win32;

namespace Menage.App.Modulos.Configuracoes;

/// <summary>Só liga eventos da tela (troca de seção, caixas de arquivo, PasswordBox) ao <see cref="ConfiguracoesViewModel"/>.</summary>
public partial class JanelaDeConfiguracoes : JanelaBase, IJanelaComParametro
{
    public const string SecaoRegrasDeCheckout = "Regras de checkout";
    public const string Id = "config.janela";


    readonly ScrollViewer[] _paineis;
    int _atual = -1;
    readonly IServicoDeJanelas _janelas;

    public JanelaDeConfiguracoes(ContextoDeJanela contexto, ConfiguracoesViewModel vm, IServicoDeJanelas janelas) : base(contexto)
    {
        _janelas = janelas;
        DataContext = vm;
        InitializeComponent();
        _paineis = [Painel1, Painel2, Painel4, Painel5, PainelProjetos, PainelAtualizacoes, PainelSsh, PainelCheckout];
        foreach (var painel in _paineis) painel.RenderTransform = new TranslateTransform();
        Navegacao.ItemsSource = ConfiguracoesViewModel.Secoes;
        Navegacao.SelectedIndex = 0;
    }

    public void Receber(object? parametro)
    {
        if (parametro is string secao && Navegacao.Items.Contains(secao)) Navegacao.SelectedItem = secao;
    }

    void AoMudarSecao(object sender, SelectionChangedEventArgs e) => Mostrar(Navegacao.SelectedIndex);

    // Troca por tempo (ease-out) só em opacidade e deslocamento: nada de layout por quadro.
    void Mostrar(int indice)
    {
        if (indice < 0 || indice == _atual) return;
        var animar = _atual >= 0 && IsLoaded;
        if (_atual >= 0) _paineis[_atual].Visibility = Visibility.Collapsed;
        _atual = indice;
        var painel = _paineis[indice];
        painel.Visibility = Visibility.Visible;
        if (!animar) return;
        painel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Animacao.Media) { EasingFunction = Animacao.Entrada });
        ((TranslateTransform)painel.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, Animacao.Media) { EasingFunction = Animacao.Entrada });
    }

    void AoGerenciarProjetos(object sender, RoutedEventArgs e) =>
        _janelas.Abrir(Menage.App.Modulos.JanelaPrincipal.JanelaDeProjetos.Id);

    void AoPersonalizar(object sender, RoutedEventArgs e) => _janelas.Abrir("personalizacao.abrir");

    void AoVerificarAtualizacoes(object sender, RoutedEventArgs e) =>
        _janelas.Abrir(JanelaSobre.Id, new PedidoDeAtualizacao());

    void AoEscolherPlink(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = "Escolha o Plink do PuTTY", Filter = "Plink (plink.exe)|plink.exe" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).ExecutavelPlink = caixa.FileName;
    }

    void AoEscolherPpk(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = "Escolha a chave do PuTTY", Filter = "Chave do PuTTY (*.ppk)|*.ppk" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).ChavePpk = caixa.FileName;
    }

    void AoEscolherWinMerge(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFileDialog { Title = "WinMergeU.exe", Filter = "WinMerge (WinMergeU.exe)|WinMergeU.exe|Executáveis (*.exe)|*.exe" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).WinMerge = caixa.FileName;
    }

    void AoEscolherTortoise(object sender, RoutedEventArgs e)
    {
        var caixa = new OpenFolderDialog { Title = "Pasta bin do TortoiseGit" };
        if (caixa.ShowDialog(this) == true) ((ConfiguracoesViewModel)DataContext).TortoiseGit = caixa.FolderName;
    }
}
