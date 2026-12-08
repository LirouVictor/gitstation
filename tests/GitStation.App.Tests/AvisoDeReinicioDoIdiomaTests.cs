using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitStation.App.Inicializacao;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class AvisoDeReinicioDoIdiomaTests
{
    sealed class ReinicioFalso(string? resposta) : IReinicioDoApp
    {
        public int Pedidos { get; private set; }

        public Task<string?> ReiniciarAsync()
        {
            Pedidos++;
            return Task.FromResult(resposta);
        }

        public Task<string?> JanelaQueFicouAbertaAsync() => Task.FromResult<string?>(null);
    }

    [Fact]
    public void Trocar_o_idioma_mostra_o_aviso_nos_dois_idiomas_e_voltar_ao_em_uso_esconde()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var anterior = CultureInfo.CurrentUICulture;
            var pasta = Directory.CreateTempSubdirectory("gitstation-reinicio-");
            try
            {
                WpfDeTeste.CarregarRecursosDoApp();
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pt-BR");
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                servicos.GetRequiredService<IServicoDeTema>().Iniciar();
                var reinicio = new ReinicioFalso("Aguarde a operação Git em andamento para reiniciar.");
                var modelo = ActivatorUtilities.CreateInstance<PersonalizacaoViewModel>(servicos, reinicio);
                var tela = new PainelDeAparencia { DataContext = modelo };
                var aviso = (FrameworkElement)tela.FindName("AvisoDeReinicio");
                await Dispatcher.Yield(DispatcherPriority.Loaded);

                modelo.PrecisaReiniciarParaIdioma.Should().BeFalse();
                aviso.Visibility.Should().Be(Visibility.Collapsed);

                modelo.Idioma = IdiomasDaInterface.Buscar("en");
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                aviso.Visibility.Should().Be(Visibility.Visible);
                modelo.AvisoDeIdioma.Should().Be("Reinicie o GitStation para ver a interface no idioma escolhido.");
                modelo.AvisoDeIdiomaNoEscolhido.Should().Be("Restart GitStation to see the interface in the chosen language.");
                modelo.TextoDoReiniciar.Should().Be("Reiniciar agora · Restart now");

                await modelo.ReiniciarAgoraCommand.ExecuteAsync(null);
                reinicio.Pedidos.Should().Be(1);
                modelo.TemMensagemDeReinicio.Should().BeTrue("uma operação Git em andamento impede o reinício e a tela diz por quê");

                modelo.Idioma = IdiomasDaInterface.Buscar("pt-BR");
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                aviso.Visibility.Should().Be(Visibility.Collapsed);
                modelo.TemMensagemDeReinicio.Should().BeFalse();
            }
            finally
            {
                CultureInfo.CurrentUICulture = anterior;
                pasta.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Reabrir_mantem_a_pasta_de_dados_e_o_tema_e_nao_abre_minimizado()
    {
        ReinicioDoApp.ArgumentosParaReabrir(["--dados", @"C:\dados teste", "--bandeja", "--tema", "claro"])
            .Should().Equal("--dados", @"C:\dados teste", "--tema", "claro");
    }

    [Theory]
    [InlineData("en-GB", "en")]
    [InlineData("EN", "en")]
    [InlineData("pt", "pt-BR")]
    [InlineData("fr", "pt-BR")]
    [InlineData(null, "pt-BR")]
    public void Cultura_regional_acha_o_idioma_da_mesma_lingua(string? codigo, string esperado) =>
        IdiomasDaInterface.Buscar(codigo).Codigo.Should().Be(esperado);
}
