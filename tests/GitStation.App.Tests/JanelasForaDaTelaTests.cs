using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

/// <summary>Janelas de teste e de galeria automática não aparecem para quem usa a máquina nem tomam o foco.</summary>
public sealed class JanelasForaDaTelaTests
{
    [Fact]
    public void Janela_pedida_no_meio_da_tela_abre_fora_da_area_visivel_e_sem_foco()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            JanelasForaDaTela.LigadoNaThread.Should().BeTrue("o host de testes liga por padrão");
            // Sem ShowActivated = false e com CabeNaTela, que traz a janela para dentro do monitor: os dois casos que apareciam.
            var janela = new Window
            {
                Style = new Style(typeof(Window)), Width = 400, Height = 300, Left = 100, Top = 100,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            CabeNaTela.Ligar(janela);
            try
            {
                janela.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                EmAlgumMonitor(janela).Should().BeFalse();
                janela.IsActive.Should().BeFalse();

                janela.Left = 200;
                janela.Top = 200;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                EmAlgumMonitor(janela).Should().BeFalse("mover depois também não traz para a tela");
                janela.ActualWidth.Should().Be(400, "o tamanho pedido continua valendo");
            }
            finally { janela.Close(); }
        });
    }

    [Theory]
    [InlineData(new[] { "--galeria-principal", @"C:\saida" }, true)]
    [InlineData(new[] { "--dados", "x", "--galeria-cherry", "saida" }, true)]
    [InlineData(new[] { "--galeria" }, false)]
    [InlineData(new[] { "--galeria", "--dados", "x" }, false)]
    [InlineData(new[] { "--projetos", "x" }, false)]
    public void So_a_galeria_com_pasta_de_saida_roda_fora_da_tela(string[] argumentos, bool automatica)
    {
        App.GaleriaAutomatica(argumentos).Should().Be(automatica);
    }

    static bool EmAlgumMonitor(Window janela) => JanelasForaDaTela.NaTela(new WindowInteropHelper(janela).Handle);
}
