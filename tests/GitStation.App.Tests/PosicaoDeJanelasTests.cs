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
                filha.ShowInTaskbar.Should().BeTrue("janela avulsa com dona e sem botão na barra vira barrinha no canto da tela ao minimizar");
            }
            finally
            {
                filha.Close();
                dona.Close();
            }
        });
    }

    [Fact]
    public void Dialogo_modal_fica_fora_da_barra_e_minimizar_leva_a_dona_junto()
    {
        WpfDeTeste.Executar(() =>
        {
            // Estilo vazio: o implícito do WPF UI (carregado por outros testes) mexe em AllowsTransparency ao minimizar.
            Window Fora() => new() { Style = new Style(typeof(Window)), Width = 200, Height = 150, Left = -3000, Top = 0, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            var dona = Fora();
            var dialogo = Fora();
            try
            {
                dona.Show();
                ServicoDeJanelas.CentralizarNaDona(dialogo, dona, modal: true);
                dialogo.WindowStartupLocation = WindowStartupLocation.Manual;
                dialogo.Show();
                dialogo.ShowInTaskbar.Should().BeFalse();

                dialogo.WindowState = WindowState.Minimized;

                dialogo.WindowState.Should().Be(WindowState.Normal, "o diálogo não vira barrinha sozinho");
                dona.WindowState.Should().Be(WindowState.Minimized, "a dona minimiza e esconde o diálogo junto");
            }
            finally
            {
                dialogo.Close();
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

    [Fact]
    public void Fechar_janela_avulsa_escolhe_a_dona_visivel_mais_proxima_e_pula_o_diff_minimizado()
    {
        WpfDeTeste.Executar(() =>
        {
            Window Fora() => new() { Style = new Style(typeof(Window)), Width = 200, Height = 150, Left = -3000,
                ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            var projetos = Fora();
            var diff = Fora();
            var explorador = Fora();
            try
            {
                projetos.Show();
                diff.Owner = projetos;
                diff.Show();
                explorador.Owner = diff;
                ServicoDeJanelas.DonaDisponivel(explorador.Owner).Should().BeSameAs(diff);

                diff.WindowState = WindowState.Minimized;
                ServicoDeJanelas.DonaDisponivel(explorador.Owner).Should().BeSameAs(projetos);

                projetos.IsEnabled = false;
                ServicoDeJanelas.DonaDisponivel(explorador.Owner).Should().BeNull();
            }
            finally
            {
                explorador.Close();
                diff.Close();
                projetos.Close();
            }
        });
    }
}
