using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class MenuDoDiffTests
{
    [Theory]
    [InlineData(TipoAlteracao.Modificado, "Descartar alterações deste arquivo...")]
    [InlineData(TipoAlteracao.Novo, "Excluir arquivo novo...")]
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
}
