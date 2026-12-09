using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed class PosicaoDeJanelasTests
{
    [Fact]
    public void Fechar_dona_executa_closing_de_cada_diff_e_respeita_veto()
    {
        var runner = new RunnerFalso();
        var servico = new ServicoDiff(new GitExecutor(runner, new AmbienteSsh(runner)));
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var dona = ForaDaTela(new Window { Style = new Style(typeof(Window)) });
            var primeiro = ForaDaTela(new JanelaDiff(servico, "repo-de-teste"));
            var segundo = ForaDaTela(new JanelaDiff(servico, "repo-de-teste"));
            var etapas = new List<string>();
            var vetar = true;
            primeiro.Closing += (_, e) => { etapas.Add("primeiro"); e.Cancel = vetar; };
            segundo.Closing += (_, _) => etapas.Add("segundo");
            dona.Closed += (_, _) => etapas.Add("dona");
            try
            {
                dona.Show();
                primeiro.Owner = segundo.Owner = dona;
                primeiro.Show();
                segundo.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                dona.Close();
                etapas.Should().Equal("primeiro");
                dona.IsVisible.Should().BeTrue();
                primeiro.IsVisible.Should().BeTrue();
                segundo.IsVisible.Should().BeTrue();
                vetar = false;
                dona.Close();
                etapas.Should().Equal("primeiro", "primeiro", "segundo", "dona");
            }
            finally
            {
                vetar = false;
                dona.Close();
                primeiro.Close();
                segundo.Close();
            }
        });
    }

    static T ForaDaTela<T>(T janela) where T : Window
    {
        janela.ShowActivated = janela.ShowInTaskbar = false;
        janela.WindowStartupLocation = WindowStartupLocation.Manual;
        janela.Left = -3000;
        return janela;
    }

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
