using System.Windows;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

public sealed class CampoComSugestoesTests
{
    [Fact]
    public void Monta_mede_e_aceita_texto_e_itens_sem_foco()
    {
        WpfDeTeste.Executar(() =>
        {
            var campo = new CampoComSugestoes { ItemsSource = new List<string> { "develop", "main" }, Text = "dev", Placeholder = "Branch" };
            campo.Measure(new Size(300, 100));
            campo.Arrange(new Rect(0, 0, 300, 40));

            campo.Text.Should().Be("dev");
            campo.ActualWidth.Should().BeGreaterThan(0);
        });
    }

    [Fact]
    public void Enter_com_alguem_ouvindo_confirma_o_texto_e_fica_no_campo() => WpfDeTeste.Executar(() =>
    {
        var campo = new CampoComSugestoes { ItemsSource = new List<string> { "release/1.0" } };
        var janela = new Window { Content = campo, Width = 300, Height = 100, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -2000 };
        janela.Show();
        var caixa = Visuais.Descendentes(campo).OfType<System.Windows.Controls.TextBox>().First();
        caixa.Text = "feature/nova";
        var confirmados = new List<string>();
        campo.Confirmou += confirmados.Add;

        var tecla = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(caixa)!, 0,
            System.Windows.Input.Key.Enter) { RoutedEvent = UIElement.PreviewKeyDownEvent };
        caixa.RaiseEvent(tecla);
        campo.Limpar();
        janela.Close();

        confirmados.Should().Equal("feature/nova");
        tecla.Handled.Should().BeTrue("o Enter adiciona o valor em vez de confirmar o diálogo");
        campo.Text.Should().BeEmpty();
    });
}
