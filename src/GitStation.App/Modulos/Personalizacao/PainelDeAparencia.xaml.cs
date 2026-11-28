using System.Windows.Controls;
using System.Windows.Input;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>Seção Aparência das Configurações. Só liga o Enter do campo de cor ao <see cref="PersonalizacaoViewModel"/>.</summary>
public partial class PainelDeAparencia : UserControl
{
    public PainelDeAparencia() => InitializeComponent();

    void AoDigitarCor(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not PersonalizacaoViewModel modelo) return;
        modelo.AplicarCampoDeCorCommand.Execute(null);
        e.Handled = true;
    }
}
