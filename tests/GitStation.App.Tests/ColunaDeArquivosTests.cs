using System.Windows.Controls;
using GitStation.App.Modulos.Diff;

namespace GitStation.App.Tests;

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
    public void Divisoria_muda_a_largura_aberta_e_recolhida_guarda_para_a_proxima_vez()
    {
        WpfDeTeste.Executar(() =>
        {
            var coluna = new ColumnDefinition();
            var painel = new AnimadorLista(coluna, 54, LarguraDaLista.Padrao);
            painel.LarguraAberta = 300;
            coluna.Width.Value.Should().Be(300);

            painel.Alternar();
            painel.LarguraAberta = 260;
            coluna.Width.Value.Should().Be(54, "recolhida continua recolhida");
            painel.Alternar();
            coluna.Width.Value.Should().Be(260);
        });
    }

    [Fact]
    public void Largura_da_lista_fica_entre_o_minimo_e_o_maximo_da_janela()
    {
        LarguraDaLista.Padrao.Should().Be(240);
        new GitStation.App.Modulos.JanelaPrincipal.PreferenciasDaJanela().LarguraDaListaDiff.Should().Be(LarguraDaLista.Padrao);
        LarguraDaLista.AposArrastar(240, 60, 1500).Should().Be(300);
        LarguraDaLista.AposArrastar(240, -200, 1500).Should().Be(LarguraDaLista.Minima);
        LarguraDaLista.AposArrastar(240, 900, 1500).Should().Be(LarguraDaLista.Maxima);
        LarguraDaLista.AposArrastar(240, 900, 800).Should().Be(320, "no máximo 40% da janela");
        LarguraDaLista.Ajustar(0).Should().Be(LarguraDaLista.Padrao, "valor salvo inválido volta ao padrão");
        LarguraDaLista.Ajustar(double.NaN).Should().Be(LarguraDaLista.Padrao);
    }

    [Fact]
    public void Marcar_novos_preserva_a_previa_e_remove_marcacoes_inexistentes()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var lista = new ListaArquivos();
            var editado = new GitStation.Core.Diff.ArquivoAlterado("app.txt", GitStation.Core.Diff.TipoAlteracao.Modificado);
            var novos = new[] { new GitStation.Core.Diff.ArquivoAlterado("um.png", GitStation.Core.Diff.TipoAlteracao.Novo), new("dois.png", GitStation.Core.Diff.TipoAlteracao.Novo) };
            lista.Definir([editado, .. novos]);

            lista.MarcarArquivosNovos();
            lista.Marcados.Should().Equal(novos);
            lista.Selecionado.Should().Be(editado);
            lista.Definir([editado, novos[1]]);
            lista.Marcados.Should().Equal(novos[1]);
        });
    }

    [Fact]
    public void Busca_filtra_por_nome_e_caminho_sem_trocar_a_previa_ou_perder_marcacoes()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new ListaArquivos();
            var arquivos = new[] { "README.md", "src/PedidoService.cs", "tests/PedidoServiceTests.cs" }
                .Select(caminho => new GitStation.Core.Diff.ArquivoAlterado(caminho, GitStation.Core.Diff.TipoAlteracao.Modificado))
                .ToArray();
            var lista = (ListBox)painel.FindName("Lista");
            var busca = (TextBox)painel.FindName("Busca");
            painel.Definir(arquivos);
            painel.AlternarTodos();
            var escolhidos = new List<GitStation.Core.Diff.ArquivoAlterado>();
            painel.Escolheu += escolhidos.Add;

            busca.Text = " pedidoservice ";
            lista.Items.OfType<ItemArquivo>().Select(i => i.Arquivo).Should().Equal(arquivos[1..]);
            var resultados = lista.ItemsSource;
            busca.Text = "pedidoservic";
            lista.ItemsSource.Should().BeSameAs(resultados);
            painel.Selecionado.Should().Be(arquivos[0]);
            painel.Marcados.Should().Equal(arquivos);

            busca.Text = "tests/";
            lista.Items.OfType<ItemArquivo>().Select(i => i.Arquivo).Should().Equal(arquivos[2]);
            busca.Text = "inexistente";
            lista.Items.Count.Should().Be(0);
            busca.Clear();
            lista.Items.Count.Should().Be(3);
            lista.SelectedIndex.Should().Be(0);
            escolhidos.Should().BeEmpty();
        });
    }

    [Fact]
    public void Lista_recolhida_mostra_iniciais_e_permite_trocar_de_arquivo()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new ListaArquivos();
            var primeiro = new GitStation.Core.Diff.ArquivoAlterado("PedidoManager.java", GitStation.Core.Diff.TipoAlteracao.Modificado)
            {
                Linhas = new(12, 3),
            };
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
            ((StackPanel)((DockPanel)nome.Parent).Parent).Visibility.Should().Be(System.Windows.Visibility.Collapsed);

            lista.SelectedIndex = 1;
            painel.AoMudarEstado(true);
            painel.Selecionado.Should().Be(segundo);
            painel.Measure(new System.Windows.Size(300, 250));
            painel.Arrange(new System.Windows.Rect(0, 0, 300, 250));
            painel.UpdateLayout();
            Textos(linha).Select(texto => texto.Text).Should().Contain(["+12", "−3"]);
        });
    }

    [Fact]
    public void Com_arquivos_marcados_trocar_de_arquivo_troca_o_diff()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new ListaArquivos { PermiteDescartar = true };
            var arquivos = new[] { "um.txt", "dois.txt", "tres.txt" }
                .Select(caminho => new GitStation.Core.Diff.ArquivoAlterado(caminho, GitStation.Core.Diff.TipoAlteracao.Modificado))
                .ToArray();
            var escolhidos = new List<GitStation.Core.Diff.ArquivoAlterado>();
            painel.Escolheu += escolhidos.Add;
            painel.Definir(arquivos);
            painel.Measure(new System.Windows.Size(300, 400));
            painel.Arrange(new System.Windows.Rect(0, 0, 300, 400));
            painel.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            painel.UpdateLayout();

            var lista = (ListBox)painel.FindName("Lista");
            for (var i = 0; i < arquivos.Length; i++)
            {
                var linha = (ListBoxItem)lista.ItemContainerGenerator.ContainerFromIndex(i);
                Caixas(linha).Single().IsChecked = true;
            }
            painel.Marcados.Should().Equal(arquivos);
            escolhidos.Clear();

            lista.SelectedIndex = 1;
            painel.Selecionado.Should().Be(arquivos[1]);
            lista.SelectedIndex = 2;
            painel.Selecionado.Should().Be(arquivos[2]);
            lista.SelectedIndex = 0;
            painel.Selecionado.Should().Be(arquivos[0]);
            escolhidos.Should().Equal(arquivos[1], arquivos[2], arquivos[0]);
            painel.Marcados.Should().Equal(arquivos, "trocar de arquivo não mexe nas marcações");
        });
    }

    static IEnumerable<CheckBox> Caixas(System.Windows.DependencyObject elemento)
    {
        if (elemento is CheckBox caixa) yield return caixa;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(elemento); i++)
            foreach (var descendente in Caixas(System.Windows.Media.VisualTreeHelper.GetChild(elemento, i)))
                yield return descendente;
    }

    static IEnumerable<TextBlock> Textos(System.Windows.DependencyObject elemento)
    {
        if (elemento is TextBlock texto) yield return texto;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(elemento); i++)
            foreach (var descendente in Textos(System.Windows.Media.VisualTreeHelper.GetChild(elemento, i)))
                yield return descendente;
    }
}
