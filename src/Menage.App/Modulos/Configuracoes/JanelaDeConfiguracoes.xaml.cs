using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Menage.App.Controles;
using Menage.App.Tema;
using Microsoft.Win32;

namespace Menage.App.Modulos.Configuracoes;

/// <summary>Só liga eventos da tela (troca de seção, caixas de arquivo, PasswordBox) ao <see cref="ConfiguracoesViewModel"/>.</summary>
public partial class JanelaDeConfiguracoes : JanelaBase
{
    public const string Id = "config.janela";


    readonly ScrollViewer[] _paineis;
    int _atual = -1;

    public JanelaDeConfiguracoes(ContextoDeJanela contexto, ConfiguracoesViewModel vm) : base(contexto)
    {
        DataContext = vm;
        InitializeComponent();
        _paineis = [Painel1, Painel2, Painel4, Painel5];
        foreach (var painel in _paineis) painel.RenderTransform = new TranslateTransform();
        Navegacao.ItemsSource = ConfiguracoesViewModel.Secoes;
        Navegacao.SelectedIndex = 0;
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
