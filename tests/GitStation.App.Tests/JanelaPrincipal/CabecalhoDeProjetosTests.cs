using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.Personalizacao;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;
using JanelaDeProjetos = GitStation.App.Modulos.JanelaPrincipal.JanelaPrincipal;

namespace GitStation.App.Tests;

public sealed class CabecalhoDeProjetosTests
{
    [Fact]
    public void Aparencia_antiga_abre_com_o_cabecalho_padrao()
    {
        var preferencias = JsonSerializer.Deserialize<PreferenciasDeAparencia>("{}");
        preferencias!.CabecalhoDeProjetos.Should().Be(ModeloDoCabecalhoDeProjetos.Padrao);
    }

    [Fact]
    public void Preferencia_muda_a_janela_aberta_e_o_cabecalho_volta_ao_padrao_quando_falta_espaco()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var pasta = Directory.CreateTempSubdirectory("gitstation-cabecalho-");
            try
            {
                var dados = new PastaDeDados(pasta.FullName);
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
                var janela = servicos.GetRequiredService<JanelaDeProjetos>();
                try { await VerificarCabecalhoAsync(janela, servicos, dados); }
                finally { janela.Close(); }
            }
            finally { pasta.Delete(recursive: true); }
        });
    }

    static async Task VerificarCabecalhoAsync(JanelaDeProjetos janela, IServiceProvider servicos, PastaDeDados dados)
    {
        var cabecalho = (CabecalhoDeProjetos)janela.FindName("Cabecalho");
        var busca = (CampoDeBusca)janela.FindName("CampoDeBusca");
        var atualizar = (FrameworkElement)janela.FindName("BotaoAtualizarStatus");
        var painel = new PainelDeAparencia { DataContext = servicos.GetRequiredService<PersonalizacaoViewModel>() };
        var opcaoPadrao = (RadioButton)painel.FindName("CabecalhoPadrao");
        var opcaoEmLinha = (RadioButton)painel.FindName("CabecalhoEmUmaLinha");
        await Dispatcher.Yield(DispatcherPriority.Loaded);

        opcaoPadrao.IsChecked.Should().BeTrue();
        Posicionar(cabecalho, 1032);
        cabecalho.EmUmaLinha.Should().BeFalse();
        opcaoEmLinha.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        opcaoEmLinha.GetBindingExpression(ToggleButton.IsCheckedProperty)!.UpdateSource();
        var salvas = new Armazenamento<PreferenciasDeAparencia>(dados, PreferenciasDeAparencia.Nome).Carregar();
        salvas.Valor.CabecalhoDeProjetos.Should().Be(ModeloDoCabecalhoDeProjetos.EmUmaLinha);

        Posicionar(cabecalho, 1032);
        cabecalho.EmUmaLinha.Should().BeTrue();
        MeioDaLinha(janela.BarraDeAcoes, cabecalho).Should().BeApproximately(MeioDaLinha(atualizar, cabecalho), 2);
        janela.BarraDeAcoes.TranslatePoint(new Point(janela.BarraDeAcoes.ActualWidth, 0), cabecalho).X
            .Should().BeLessThan(busca.TranslatePoint(new Point(), cabecalho).X);

        Posicionar(cabecalho, 650);
        cabecalho.EmUmaLinha.Should().BeFalse();
        cabecalho.ResumoAoLadoDasAcoes.Should().BeTrue();
        MeioDaLinha(janela.BarraDeAcoes, cabecalho).Should().BeGreaterThan(MeioDaLinha(atualizar, cabecalho));
        Posicionar(cabecalho, 500);
        cabecalho.ResumoAoLadoDasAcoes.Should().BeFalse();
        Posicionar(cabecalho, 1032);
        cabecalho.EmUmaLinha.Should().BeTrue();

        opcaoPadrao.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        opcaoPadrao.GetBindingExpression(ToggleButton.IsCheckedProperty)!.UpdateSource();
        Posicionar(cabecalho, 1032);
        cabecalho.EmUmaLinha.Should().BeFalse();
    }

    static void Posicionar(CabecalhoDeProjetos cabecalho, double largura)
    {
        cabecalho.Measure(new Size(largura, double.PositiveInfinity));
        cabecalho.Arrange(new Rect(0, 0, largura, cabecalho.DesiredSize.Height));
        cabecalho.UpdateLayout();
    }

    static double MeioDaLinha(FrameworkElement elemento, CabecalhoDeProjetos cabecalho) =>
        elemento.TranslatePoint(new Point(0, elemento.ActualHeight / 2), cabecalho).Y;
}
