using System.Windows;
using System.Windows.Interop;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

public sealed class PosicaoDeJanelasTests
{
    [Fact]
    public void Janela_secundaria_usa_a_posicao_da_dona()
    {
        WpfDeTeste.Executar(() =>
        {
            var dona = new Window();
            var filha = new Window { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            try
            {
                new WindowInteropHelper(dona).EnsureHandle();
                ServicoDeJanelas.CentralizarNaDona(filha, dona);

                filha.Owner.Should().BeSameAs(dona);
                filha.WindowStartupLocation.Should().Be(WindowStartupLocation.CenterOwner);
                filha.ShowInTaskbar.Should().BeFalse();
            }
            finally
            {
                filha.Close();
                dona.Close();
            }
        });
    }

    [Theory]
    [InlineData(true, true, WindowState.Normal, false, true)]
    [InlineData(true, true, WindowState.Maximized, false, true)]
    [InlineData(true, true, WindowState.Minimized, false, false)]
    [InlineData(true, true, WindowState.Normal, true, false)]
    [InlineData(false, true, WindowState.Normal, false, false)]
    [InlineData(true, false, WindowState.Normal, false, false)]
    public void Fechar_popup_respeita_o_estado_da_dona_e_o_foco_de_outra_janela(
        bool visivel, bool habilitada, WindowState estado, bool outraAtiva, bool esperado)
    {
        ServicoDeJanelas.PodeReativarDona(visivel, habilitada, estado, outraAtiva).Should().Be(esperado);
    }
}
