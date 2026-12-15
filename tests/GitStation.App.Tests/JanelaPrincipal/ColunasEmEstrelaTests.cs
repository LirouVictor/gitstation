using System.IO;
using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>As colunas em estrela da grade de projetos cabem na área: sem barra horizontal e sem coluna abaixo do mínimo.</summary>
public sealed class ColunasEmEstrelaTests
{
    [Fact]
    public void Divisao_trava_os_minimos_e_reparte_o_resto_na_proporcao_dos_pesos()
    {
        var larguras = ColunasEmEstrela.Dividir(600, [(1, 100), (1, 300), (2, 0)]);

        larguras.Should().Equal(100, 300, 200);
        larguras.Sum().Should().Be(600);
    }

    [Fact]
    public void Area_menor_que_os_minimos_fica_nos_minimos()
    {
        ColunasEmEstrela.Dividir(100, [(1, 80), (1, 80)]).Should().Equal(80, 80);
    }

    [Fact]
    public void Grade_de_projetos_cabe_na_janela_sem_rolagem_horizontal()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-colunas-");
        try
        {
            // Projetos que bastam para a barra vertical aparecer: ela tira largura da área das linhas.
            for (var i = 0; i < 14; i++) Directory.CreateDirectory(Path.Combine(dados.FullName, "projetos", $"projeto-{i:00}", ".git"));
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Path.Combine(dados.FullName, "projetos")]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                SemLimiteDaTela(janela);
                janela.Width = 1300;
                janela.Height = 712;
                janela.Show();
                try
                {
                    await Ocioso(janela);
                    var rolagem = Visuais.Descendentes(janela.Grade).OfType<ScrollViewer>().First();
                    rolagem.ComputedVerticalScrollBarVisibility.Should().Be(Visibility.Visible);
                    foreach (var largura in new[] { 1300, 1360, 1400, 1680, 1280, 1360 })
                    {
                        janela.Width = largura;
                        await Ocioso(janela);
                        janela.ActualWidth.Should().Be(largura, "a janela tem a largura pedida, maior ou não que a tela da máquina");
                        Conferir(janela, rolagem, $"{largura} px");
                    }

                    // Mudança de largura feita pelo usuário (arraste) também passa pela divisão.
                    var situacao = janela.Grade.Columns.First(c => PreferenciasDeColunas.GetId(c) == "situacao");
                    situacao.Width = new DataGridLength(situacao.ActualWidth * 3, DataGridLengthUnitType.Star);
                    await Ocioso(janela);
                    Conferir(janela, rolagem, "depois de alargar a Situação");
                    situacao.ActualWidth.Should().BeGreaterThan(situacao.MinWidth + 20);
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    /// <summary>
    /// O Windows limita a janela ao tamanho da tela (WM_GETMINMAXINFO): no runner do CI, de 1024x768, a janela de
    /// 1300 px ficava com uns 1024 e a grade não cabia. O teste mede larguras de janela, não a tela da máquina.
    /// </summary>
    static void SemLimiteDaTela(Window janela)
    {
        // Subclasse por cima da janela do WPF: um gancho do HwndSource chega tarde, depois de o WPF ler o limite.
        SetWindowSubclass(new WindowInteropHelper(janela).EnsureHandle(), SemLimite, 1, 0).Should().BeTrue();
    }

    static readonly ProcDaSubclasse SemLimite = (janela, mensagem, w, l, _, _) =>
    {
        if (mensagem != 0x0024) return DefSubclassProc(janela, mensagem, w, l);
        // O WPF guarda o máximo que o Windows propôs e limita o Width a ele: o valor maior vai antes dele ler.
        Marshal.WriteInt32(l, 32, 4000);
        Marshal.WriteInt32(l, 36, 4000);
        return DefSubclassProc(janela, mensagem, w, l);
    };

    delegate nint ProcDaSubclasse(nint janela, uint mensagem, nint w, nint l, nuint id, nuint dados);

    [DllImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowSubclass(nint janela, ProcDaSubclasse proc, nuint id, nuint dados);

    [DllImport("comctl32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern nint DefSubclassProc(nint janela, uint mensagem, nint w, nint l);

    static async Task Ocioso(Window janela)
    {
        await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    static void Conferir(Modulos.JanelaPrincipal.JanelaPrincipal janela, ScrollViewer rolagem, string quando)
    {
        rolagem.ExtentWidth.Should().BeLessThanOrEqualTo(rolagem.ViewportWidth, quando);
        rolagem.ComputedHorizontalScrollBarVisibility.Should().Be(Visibility.Collapsed, quando);
        foreach (var coluna in janela.Grade.Columns.Where(c => c.Visibility == Visibility.Visible))
            coluna.ActualWidth.Should().BeGreaterThanOrEqualTo(coluna.MinWidth - 0.5, $"{coluna.Header} em {quando}");
    }
}
