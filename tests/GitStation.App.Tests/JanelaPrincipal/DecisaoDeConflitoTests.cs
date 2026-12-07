using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class DecisaoDeConflitoTests
{
    [Fact]
    public void Lista_os_arquivos_com_a_etiqueta_do_tipo_de_conflito()
    {
        ComJanela("M  src/Cliente.java\nUU src/Pedido.java\nUD pom.xml", janela =>
        {
            var lista = (ListBox)janela.FindName("Arquivos");
            lista.Items.Cast<ArquivoDoConflitoVisual>().Should().Equal(
                new ArquivoDoConflitoVisual("src/Pedido.java", new("alterado dos dois lados", TomDeCor.Vermelho)),
                new ArquivoDoConflitoVisual("pom.xml", new("excluído de um lado, alterado do outro", TomDeCor.Vermelho)),
                new ArquivoDoConflitoVisual("src/Cliente.java", new("sem conflito", TomDeCor.Neutro)));
            lista.Visibility.Should().Be(Visibility.Visible);
            ((FrameworkElement)janela.FindName("SemArquivos")).Visibility.Should().Be(Visibility.Collapsed);
            System.Windows.Automation.AutomationProperties.GetName(lista).Should().NotBeNullOrWhiteSpace();
            VirtualizingPanel.GetIsVirtualizing(lista).Should().BeTrue();
        });
    }

    [Fact]
    public void Sem_arquivos_mostra_o_aviso_no_lugar_da_lista()
    {
        ComJanela("", janela =>
        {
            ((ListBox)janela.FindName("Arquivos")).Visibility.Should().Be(Visibility.Collapsed);
            ((TextBlock)janela.FindName("SemArquivos")).Visibility.Should().Be(Visibility.Visible);
        });
    }

    static void ComJanela(string status, Action<JanelaDeDecisaoDeConflito> corpo) => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        var dados = Directory.CreateTempSubdirectory("gitstation-conflito-");
        try
        {
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
            var janela = servicos.GetRequiredService<JanelaDeDecisaoDeConflito>();
            try
            {
                janela.Receber(new ConflitoDoGit("Merge", new Projeto("loja-core", @"C:\x\core", []), "Conflito no merge de develop", status, null,
                    "Já resolvi", "Pular este projeto", "Abortar tudo"));
                corpo(janela);
            }
            finally { janela.Close(); }
        }
        finally { dados.Delete(recursive: true); }
    });
}
