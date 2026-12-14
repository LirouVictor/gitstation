using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class MensagemDaCorNaTelaTests
{
    [Fact]
    public void Sem_erro_a_linha_da_mensagem_da_cor_nao_ocupa_espaco()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var pasta = Directory.CreateTempSubdirectory("gitstation-cor-");
            try
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                servicos.GetRequiredService<IServicoDeTema>().Iniciar();
                var modelo = ActivatorUtilities.CreateInstance<PersonalizacaoViewModel>(servicos);
                var tela = new PainelDeAparencia { DataContext = modelo };
                var mensagem = (FrameworkElement)tela.FindName("MensagemDaCor");
                await Dispatcher.Yield(DispatcherPriority.Loaded);

                mensagem.Visibility.Should().Be(Visibility.Collapsed, "a linha vazia abria um vão maior antes do Tamanho do texto");

                modelo.CampoDeCor = "xyz";
                modelo.AplicarCampoDeCorCommand.Execute(null);
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                mensagem.Visibility.Should().Be(Visibility.Visible);

                modelo.CorPadraoCommand.Execute(null);
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                mensagem.Visibility.Should().Be(Visibility.Collapsed);
            }
            finally
            {
                pasta.Delete(recursive: true);
            }
        });
    }
}
