using GitStation.App.Controles;
using GitStation.Core.Interacao;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

public sealed class ConfirmacaoDestrutivaNoDialogoTests
{
    [Fact]
    public void Detalhes_longos_quebram_linha_sem_barra_horizontal()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var mensagem = new ConteudoDeMensagem(TipoDeSelo.Pergunta, "Excluir", detalhes: [new string('a', 300)]);
            System.Windows.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(mensagem.Detalhes)
                .Should().Be(System.Windows.Controls.ScrollBarVisibility.Disabled);
            var texto = (System.Windows.Controls.TextBlock)mensagem.Detalhes.ItemTemplate.LoadContent();
            texto.TextWrapping.Should().Be(System.Windows.TextWrapping.Wrap);
        });
    }

    [Theory]
    [InlineData(true, ControlAppearance.Danger)]
    [InlineData(false, ControlAppearance.Primary)]
    public void Confirmar_destrutivo_pinta_o_botao_principal_de_vermelho(bool destrutiva, ControlAppearance esperada)
    {
        ControlAppearance aparencia = default;
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var conteudo = new ConteudoDeMensagem(TipoDeSelo.Pergunta, "Excluir", "Apaga as branches.");
            var dialogo = ServicoDeDialogos.Montar(new ContentDialogHost(), conteudo, "Confirmar", "Cancelar", destrutiva);
            aparencia = dialogo.PrimaryButtonAppearance;
        });

        aparencia.Should().Be(esperada);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Opcao_da_confirmacao_comeca_desmarcada_e_obrigatoria_so_permite_confirmar_marcada(bool obrigatoria)
    {
        var opcao = new OpcaoDaPrevia("Remover também as 2 operações para retomar", obrigatoria);
        bool habilitadoAoAbrir = false, habilitadoMarcada = false, habilitadoDesmarcada = false, visivel = false;
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var conteudo = new ConteudoDeMensagem(TipoDeSelo.Pergunta, "Limpar", "Remover?", opcao: opcao);
            visivel = conteudo.CaixaDaOpcao.Visibility == System.Windows.Visibility.Visible && conteudo.CaixaDaOpcao.IsChecked == false;
            habilitadoAoAbrir = conteudo.PodeConfirmar;
            conteudo.CaixaDaOpcao.IsChecked = true;
            habilitadoMarcada = conteudo.PodeConfirmar;
            opcao.Marcada.Should().BeTrue();
            conteudo.CaixaDaOpcao.IsChecked = false;
            habilitadoDesmarcada = conteudo.PodeConfirmar;
        });

        visivel.Should().BeTrue();
        habilitadoAoAbrir.Should().Be(!obrigatoria);
        habilitadoMarcada.Should().BeTrue();
        habilitadoDesmarcada.Should().Be(!obrigatoria);
        opcao.Marcada.Should().BeFalse();
    }
}
