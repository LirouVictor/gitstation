using System.IO;
using System.Windows;
using System.Windows.Controls;
using Menage.App.Controles;
using Menage.App.Modulos.Configuracoes;
using Menage.App.Modulos.Instalacoes;
using Menage.App.Modulos.JanelaPrincipal;
using Menage.Core.Armazenamento;
using Menage.Core.Atualizacao;
using Menage.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace Menage.App.Tests;

public sealed class PaineisDeConfiguracaoTests
{
    [Fact]
    public void Atualizacoes_e_projetos_abrem_dentro_das_configuracoes()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-config-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var atualizador = new ServicoDeInstalacoes(new SemInstalador(), new(null, null), Path.Combine(dados.FullName, "atualizacao.json"), "0.1.7");
                var janela = new JanelaDeConfiguracoes(servicos.GetRequiredService<ContextoDeJanela>(),
                    servicos.GetRequiredService<ConfiguracoesViewModel>(), new JanelasFalsas(),
                    new SobreViewModel(atualizador, new DetectorDoAppAntigo(), ModoDeInicio.Ler([])),
                    servicos.GetRequiredService<PainelDeProjetos>());
                try
                {
                    var atualizacoes = (PainelDeAtualizacoes)janela.FindName("PainelAtualizacoes");
                    var projetos = (ContentControl)janela.FindName("PainelProjetos");
                    var salvar = (Button)janela.FindName("SalvarConfig");
                    janela.Receber(JanelaDeConfiguracoes.SecaoAtualizacoes);
                    atualizacoes.Visibility.Should().Be(Visibility.Visible);
                    atualizacoes.DataContext.Should().BeOfType<SobreViewModel>();
                    projetos.Visibility.Should().Be(Visibility.Collapsed);
                    salvar.Visibility.Should().Be(Visibility.Collapsed);

                    janela.Receber(JanelaDeConfiguracoes.SecaoProjetos);
                    projetos.Visibility.Should().Be(Visibility.Visible);
                    projetos.Content.Should().BeOfType<PainelDeProjetos>();
                    atualizacoes.Visibility.Should().Be(Visibility.Collapsed);
                }
                finally
                {
                    janela.Close();
                }
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    sealed class SemInstalador : IFabricaDeGerente
    {
        public IGerenteDeInstalacao? Criar(string? origem, string? canal) => null;
    }
}
