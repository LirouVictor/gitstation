using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace GitStation.App.Tests;

public sealed class MenuDeContextoTests
{
    /// <summary>
    /// O Mais da barra flutuante abre perto do pé da tela com as pílulas que transbordaram. O WPF encolhe o menu ao espaço
    /// que sobra; sem rolagem no modelo, os últimos itens ficavam inalcançáveis.
    /// </summary>
    [Fact]
    public void Menu_que_nao_cabe_na_tela_rola_ate_o_ultimo_item()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var area = SystemParameters.WorkArea;
            var menu = new ContextMenu { Placement = PlacementMode.AbsolutePoint, HorizontalOffset = area.Left + 20, VerticalOffset = area.Bottom - 160 };
            // Itens que somam mais que a área útil inteira (cada um tem bem mais de 16 px): não cabe nem abaixo nem acima do ponto,
            // em qualquer monitor. Com 20 fixos, num monitor alto o WPF subia o menu e ele cabia sem rolagem.
            var quantidade = (int)Math.Ceiling(area.Height / 16) + 5;
            for (var i = 0; i < quantidade; i++) menu.Items.Add(new Wpf.Ui.Controls.MenuItem { Header = "Item " + i });
            menu.IsOpen = true;
            try
            {
                await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var rolagem = Descendentes(menu).OfType<ScrollViewer>().Should().ContainSingle("os itens ficam dentro de uma rolagem").Subject;
                rolagem.ScrollableHeight.Should().BeGreaterThan(0, "o menu foi encolhido ao espaço da tela");
                rolagem.ScrollToEnd();
                await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var ultimo = (FrameworkElement)menu.ItemContainerGenerator.ContainerFromIndex(quantidade - 1);
                var topo = ultimo.TransformToAncestor(rolagem).Transform(new Point(0, 0)).Y;
                topo.Should().BeInRange(0, rolagem.ViewportHeight - ultimo.ActualHeight + 1, "o último item aparece depois de rolar");
            }
            finally
            {
                menu.IsOpen = false;
            }
        });
    }

    static IEnumerable<DependencyObject> Descendentes(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            yield return filho;
            foreach (var neto in Descendentes(filho)) yield return neto;
        }
    }
}
