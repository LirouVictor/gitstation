using System.Windows.Controls;
using System.Windows.Input;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>Seção Atalhos das Configurações. A captura da tecla é a única lógica de tela; o resto é do <see cref="PersonalizacaoViewModel"/>.</summary>
public partial class PainelDeAtalhos : UserControl
{
    public PainelDeAtalhos() => InitializeComponent();

    void AoCapturar(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) return;
        e.Handled = true;
        if (ServicoDeAtalhos.De(e) is { } gesto && DataContext is PersonalizacaoViewModel modelo)
        {
            Captura.Text = gesto.ToString();
            modelo.DefinirAtalho(gesto);
        }
    }
}
