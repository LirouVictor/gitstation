using System.Windows.Controls;

namespace GitStation.App.Modulos.Instalacoes;

public partial class PainelDeAtualizacoes : UserControl
{
    public PainelDeAtualizacoes() => InitializeComponent();

    void AoSelecionarVersao(object sender, SelectionChangedEventArgs e) => RolagemDasNotas?.ScrollToTop();
}
