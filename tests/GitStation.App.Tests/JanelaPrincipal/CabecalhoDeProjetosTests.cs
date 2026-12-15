using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;
using JanelaDeProjetos = GitStation.App.Modulos.JanelaPrincipal.JanelaPrincipal;

namespace GitStation.App.Tests;

/// <summary>O cabeçalho da tela de projetos é só o cartão de ações: sem título, com o contador ao lado das pílulas quando cabe.</summary>
public sealed class CabecalhoDeProjetosTests
{
    [Theory]
    [InlineData("\"Padrao\"")]
    [InlineData("\"EmUmaLinha\"")]
    public void Aparencia_com_a_opcao_antiga_do_cabecalho_abre_sem_erro(string valor)
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-cabecalho-antigo-");
        try
        {
            File.WriteAllText(Path.Combine(pasta.FullName, PreferenciasDeAparencia.Nome + ".json"),
                "{\"versao\":1,\"dados\":{\"modo\":\"Escuro\",\"cabecalhoDeProjetos\":" + valor + "}}");
            var lidas = new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(pasta.FullName), PreferenciasDeAparencia.Nome).Carregar();
            lidas.EhOk.Should().BeTrue();
            lidas.Valor.Modo.Should().Be(ModoDeTema.Escuro);
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(1000, 120, 800, 400, true)]   // contador e pílulas com nome cabem juntos
    [InlineData(850, 120, 800, 400, false)]   // juntos não cabem, mas as pílulas sozinhas ficam com nome: contador em cima
    [InlineData(700, 120, 800, 400, true)]    // as pílulas já viram ícones: o contador vai para o lado
    [InlineData(450, 120, 800, 400, false)]   // nem ao lado dos ícones
    public void Contador_vai_para_a_linha_das_pilulas_sem_tirar_o_nome_delas(double area, double resumo, double comNome, double soIcone, bool aoLado)
    {
        CabecalhoDeProjetos.ResumoAoLado(area, resumo, comNome, soIcone).Should().Be(aoLado);
    }

    [Fact]
    public void Janela_sem_titulo_com_o_contador_ao_lado_das_pilulas_quando_cabe()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var pasta = Directory.CreateTempSubdirectory("gitstation-cabecalho-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                var janela = servicos.GetRequiredService<JanelaDeProjetos>();
                try
                {
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                    janela.FindName("TituloProjetos").Should().BeNull("o título saiu: a busca no topo e a grade já dizem onde se está");
                    var cabecalho = (CabecalhoDeProjetos)janela.FindName("Cabecalho");
                    var resumo = (FrameworkElement)janela.FindName("ResumoDosProjetos");
                    var pilulas = janela.BarraDeAcoes;

                    Posicionar(cabecalho, 3000);
                    cabecalho.ResumoAoLadoDasAcoes.Should().BeTrue();
                    MeioDaLinha(pilulas, cabecalho).Should().BeApproximately(MeioDaLinha(resumo, cabecalho), 2);
                    pilulas.TranslatePoint(new Point(), cabecalho).X.Should().BeGreaterThan(resumo.TranslatePoint(new Point(resumo.ActualWidth, 0), cabecalho).X);

                    // Logo abaixo do que cabe com nome, mas ainda largo para as pílulas sozinhas com nome: o contador volta para cima.
                    var comNome = pilulas.LarguraCompleta(pilulas.Espaco);
                    Posicionar(cabecalho, comNome + cabecalho.Margin.Left + cabecalho.Margin.Right + 18 + 20);
                    cabecalho.ResumoAoLadoDasAcoes.Should().BeFalse();
                    MeioDaLinha(pilulas, cabecalho).Should().BeGreaterThan(MeioDaLinha(resumo, cabecalho));
                }
                finally { janela.Close(); }
            }
            finally { pasta.Delete(recursive: true); }
        });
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
