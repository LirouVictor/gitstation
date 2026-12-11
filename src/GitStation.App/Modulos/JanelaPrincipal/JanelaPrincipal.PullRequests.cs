using System.Windows;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    void AoAbrirPullRequest(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ItemDeProjeto { ConsultaDePullRequest.PullRequest.Url: { } url } })
            _doProjeto.AbrirPullRequest(url);
    }
}
