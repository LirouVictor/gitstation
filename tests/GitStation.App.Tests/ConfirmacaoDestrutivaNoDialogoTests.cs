using GitStation.App.Controles;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

public sealed class ConfirmacaoDestrutivaNoDialogoTests
{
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
}
