using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.Core.Busca;

namespace GitStation.App.Tests;

public sealed class CampoComSugestoesTests
{
    [Fact]
    public void Mover_janela_fecha_sugestoes_e_preserva_texto() => WpfDeTeste.Executar(() =>
    {
        var campo = new CampoComSugestoes { ItemsSource = new[] { "develop" }, Text = "dev" };
        var janela = new Window { Content = campo, Width = 300, Height = 100, ShowActivated = false, Left = -2000 };
        janela.Show();
        try
        {
            janela.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            var caixa = (TextBox)campo.Children[0];
            var popup = (Popup)campo.Children[1];
            void MostrarSugestoes() => caixa.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(caixa)!, 0, Key.Down) { RoutedEvent = UIElement.PreviewKeyDownEvent });

            MostrarSugestoes();
            popup.IsOpen.Should().BeTrue();
            janela.Left += 50;

            popup.IsOpen.Should().BeFalse();
            campo.Text.Should().Be("dev");
            MostrarSugestoes();
            popup.IsOpen.Should().BeTrue();
        }
        finally { janela.Close(); }
    });

    [Fact]
    public void Sugestao_de_arquivo_mostra_nome_antes_da_pasta_e_preserva_caminho() => WpfDeTeste.Executar(() =>
    {
        const string caminho = "src/loja-core/servicos/PedidoService.cs";
        var apresentador = new ContentPresenter
        {
            ContentTemplate = CampoComSugestoes.Modelo(caminho: true),
            Content = new Sugestao(caminho, [new(caminho.IndexOf("Pedido", StringComparison.Ordinal), 6)]),
        };
        apresentador.Measure(new Size(250, 100));
        var linhas = (StackPanel)System.Windows.Media.VisualTreeHelper.GetChild(apresentador, 0);
        var nome = (TextBlock)linhas.Children[0];
        var pasta = (TextBlock)linhas.Children[1];

        nome.Inlines.OfType<Run>().Select(run => run.Text).Should().Equal("Pedido", "Service.cs");
        pasta.Inlines.OfType<Run>().Select(run => run.Text).Should().Equal("src/loja-core/servicos");
        linhas.ToolTip.Should().Be(caminho);

        apresentador.Content = new Sugestao("README.md", []);
        apresentador.Measure(new Size(250, 100));
        nome.Inlines.OfType<Run>().Select(run => run.Text).Should().Equal("README.md");
        pasta.Visibility.Should().Be(Visibility.Collapsed);
    });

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
