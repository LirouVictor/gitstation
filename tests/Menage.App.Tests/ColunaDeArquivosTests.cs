using System.Windows.Controls;
using Menage.App.Modulos.Diff;

namespace Menage.App.Tests;

public sealed class ColunaDeArquivosTests
{
    [Fact]
    public void Recolher_e_expandir_reserva_a_largura_correta()
    {
        WpfDeTeste.Executar(() =>
        {
            var coluna = new ColumnDefinition();
            var painel = new AnimadorLista(coluna, 54, 330);
            var estados = new List<bool>();
            painel.Terminou += estados.Add;

            painel.Alternar();
            coluna.Width.Value.Should().Be(54);
            painel.Alternar();
            coluna.Width.Value.Should().Be(330);
            estados.Should().Equal(false, true);
        });
    }

    [Fact]
    public void Lista_recolhida_mostra_iniciais_e_permite_trocar_de_arquivo()
    {
        WpfDeTeste.Executar(() =>
        {
            var app = new System.Windows.Application();
            app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
            var painel = new ListaArquivos();
            var primeiro = new Menage.Core.Diff.ArquivoAlterado("PedidoManager.java", Menage.Core.Diff.TipoAlteracao.Modificado);
            var segundo = primeiro with { Caminho = "PedidoService.java" };
            painel.Definir([primeiro, segundo]);
            painel.AoMudarEstado(false);
            painel.Measure(new System.Windows.Size(54, 250));
            painel.Arrange(new System.Windows.Rect(0, 0, 54, 250));

            painel.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            painel.UpdateLayout();

            var lista = (ListBox)painel.FindName("Lista");
            lista.Visibility.Should().Be(System.Windows.Visibility.Visible);
            var linha = (ListBoxItem)lista.ItemContainerGenerator.ContainerFromIndex(0);
            var iniciais = Textos(linha).Single(texto => texto.Text == "PM");
            iniciais.Visibility.Should().Be(System.Windows.Visibility.Visible);
            iniciais.ActualWidth.Should().BeGreaterThan(0);
            var nome = Textos(linha).Single(texto => texto.Text == primeiro.Nome);
            ((StackPanel)nome.Parent).Visibility.Should().Be(System.Windows.Visibility.Collapsed);

            lista.SelectedIndex = 1;
            painel.AoMudarEstado(true);
            painel.Selecionado.Should().Be(segundo);
        });
    }

    static IEnumerable<TextBlock> Textos(System.Windows.DependencyObject elemento)
    {
        if (elemento is TextBlock texto) yield return texto;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(elemento); i++)
            foreach (var descendente in Textos(System.Windows.Media.VisualTreeHelper.GetChild(elemento, i)))
                yield return descendente;
    }
}
