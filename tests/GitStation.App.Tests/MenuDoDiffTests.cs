using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Tema;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class MenuDoDiffTests
{
    [Theory]
    [InlineData(false, "DiffAjudaAcoes")]
    [InlineData(true, "ConflitoAjudaAcoes")]
    public void Ajuda_tem_os_topicos_do_contexto(bool conflito, string acoes)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var ajuda = new AjudaDoDiff { DoConflito = conflito };

            ajuda.Botao.Menu!.Items.OfType<MenuItem>()
                .Select(item => item.Header).Should().Equal(ajuda.Cores.Header, ajuda.Botoes.Header);
            ajuda.ChaveDasAcoes.Should().Be(acoes);
        });
    }

    [Theory]
    [InlineData("dracula", false, "#50FA7B")]
    [InlineData("monokai", false, "#A6E22E")]
    [InlineData("dracula", true, "#FF5F70")]
    [InlineData("catppuccin-latte", true, "#B52A3A")]
    public void Legenda_usa_o_realce_do_editor_selecionado(string id, bool conflito, string cor) => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var tema = TemasDoEditor.Buscar(id);
        var app = new CatalogoDeTemas().BuscarOuPadrao(CatalogoDeTemas.IdEscuro);
        var legenda = LegendaDoDiff.Montar(conflito, tema.Nome, tema.Paleta(app));
        var secao = (StackPanel)legenda.Children[0];
        var linha = (DockPanel)secao.Children[1];
        var amostra = (Border)((Border)linha.Children[0]).Child;
        var pincel = (SolidColorBrush)amostra.Background;

        ((TextBlock)secao.Children[0]).Text.Should().Contain(tema.Nome);
        Color.FromRgb(pincel.Color.R, pincel.Color.G, pincel.Color.B).Should().Be((Color)ColorConverter.ConvertFromString(cor));
    });

    [Theory]
    [InlineData(TipoAlteracao.Modificado, "Descartar alterações deste arquivo…")]
    [InlineData(TipoAlteracao.Novo, "Excluir arquivo novo…")]
    public void Menu_dispara_a_acao_para_o_arquivo_clicado(TipoAlteracao tipo, string titulo)
    {
        WpfDeTeste.Executar(() =>
        {
            var alvo = new ArquivoAlterado("imagem.png", tipo);
            var linha = new ItemArquivo(alvo, Brushes.Black, Brushes.White);
            ArquivoAlterado? clicado = null;
            var item = ListaArquivos.CriarAcaoLocal(linha, arquivo => clicado = arquivo);

            item.Header.Should().Be(titulo);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            clicado.Should().Be(alvo);
        });
    }

    [Fact]
    public void Exportar_conflito_age_no_arquivo_do_menu_mesmo_quando_outro_esta_selecionado() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var lista = new ListaArquivos();
        var selecionado = new ArquivoAlterado("ja-aberto.txt", TipoAlteracao.EmConflito);
        var alvo = new ArquivoAlterado("pasta/conflito.txt", TipoAlteracao.EmConflito);
        lista.Definir([selecionado, alvo]);
        ArquivoAlterado? exportado = null;
        lista.PediuExportarConflito += arquivo => exportado = arquivo;

        var menu = lista.CriarMenu(new ItemArquivo(alvo, Brushes.Black, Brushes.White));
        var item = menu.Items.OfType<MenuItem>().Should().ContainSingle().Which;
        item.Header.Should().Be("Exportar arquivo em conflito…");
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        exportado.Should().Be(alvo);
        lista.Selecionado.Should().Be(selecionado);
    });

    [Fact]
    public void Marcar_todos_marca_a_lista_inteira_e_o_segundo_clique_desmarca() => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var lista = new ListaArquivos();
        lista.Definir([new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), new ArquivoAlterado("b.txt", TipoAlteracao.Novo),
            new ArquivoAlterado("c/d.txt", TipoAlteracao.Excluido)]);
        var avisos = 0;
        lista.MarcacaoMudou += () => avisos++;

        lista.AlternarTodos();
        lista.Marcados.Should().HaveCount(3);
        lista.TodosMarcados.Should().BeTrue();

        lista.AlternarTodos();
        lista.Marcados.Should().BeEmpty();
        avisos.Should().Be(2);
    });
}
