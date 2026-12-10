using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class MenuDoDiffTests
{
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
