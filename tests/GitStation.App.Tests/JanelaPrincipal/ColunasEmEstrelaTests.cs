using System.IO;
using System.Windows;
using System.Windows.Controls;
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
