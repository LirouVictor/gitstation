using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Comandos;
using GitStation.App.Modulos.Branches;
using GitStation.Core.Armazenamento;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class ComparacaoDeBranchesTests
{
    [Fact]
    public void Compara_branch_selecionada_com_atual_e_permite_trocar_os_lados()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.AvancarOrigin();
        var dados = Directory.CreateTempSubdirectory("gitstation-comparacao-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var configuracao = servicos.GetRequiredService<IConfiguracaoDeProjetos>();
                var pasta = Path.GetFileName(repo.Caminho);
                configuracao.SalvarRaiz(repo.Raiz, [pasta], [pasta]).EhOk.Should().BeTrue();
                var projeto = configuracao.Projetos.Single(p => p.Caminho == repo.Caminho);
                var comando = servicos.GetRequiredService<ICatalogoDeComandos>().Obter("projeto.comparar-branches");
                comando!.Texto.Should().Be("Comparar branches");
                BarraDeAcoesViewModel.Definicoes.Should().NotContain(d => d.IdPrincipal == comando.Id);
                BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Branch").IdsDoMenu.Should().Contain(comando.Id);
                var janela = servicos.GetRequiredService<JanelaCompararBranches>();
                janela.Receber(new PedidoDeComparacao(projeto));
                janela.ShowActivated = janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    await janela.RecarregarAsync();
                    janela.Esquerda.SelectedItem.Should().Be("main");
                    janela.Direita.SelectedItem.Should().BeNull();
                    janela.UpdateLayout();
                    var pesquisa = (TextBox)janela.Direita.Template.FindName("PART_EditableTextBox", janela.Direita);
                    pesquisa.Text = "igin/mai";
                    janela.Direita.Items.Cast<string>().Should().Equal("origin/main (remota)");
                    janela.Direita.SelectedIndex = 0;
                    janela.Direita.Items.Cast<string>().Should().Contain("develop");
                    janela.Receber(new PedidoDeComparacao(projeto, "develop"));
                    await janela.RecarregarAsync();
                    janela.Esquerda.SelectedItem.Should().Be("main");
                    janela.Direita.SelectedItem.Should().Be("develop");
                    for (var i = 0; i < 200 && janela.SoDireita.ItemsSource is null; i++) await Task.Delay(25);
                    janela.SoDireita.Items.Count.Should().Be(1);
                    janela.SoEsquerda.Items.Count.Should().Be(0);
                    janela.Inverter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    janela.Esquerda.SelectedItem.Should().Be("develop");
                    janela.Direita.SelectedItem.Should().Be("main");
                    janela.Inverter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    janela.Esquerda.SelectedItem = "feature/exemplo";
                    for (var i = 0; i < 200 && janela.SoEsquerda.ItemsSource is null; i++) await Task.Delay(25);
                    janela.SoEsquerda.Items.Count.Should().Be(1);
                    janela.Esquerda.SelectedItem = "main";
                    janela.Direita.SelectedItem = "origin/main (remota)";
                    janela.Direita.SelectedItem.Should().Be("origin/main (remota)");
                    janela.BuscarRemotas.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (var i = 0; i < 400 && !janela.BuscarRemotas.IsEnabled; i++) await Task.Delay(25);
                    janela.BuscarRemotas.IsEnabled.Should().BeTrue();
                    for (var i = 0; i < 200 && janela.SoDireita.ItemsSource is null; i++) await Task.Delay(25);
                    janela.Direita.SelectedItem.Should().Be("origin/main (remota)");
                    janela.SoDireita.Items.Count.Should().Be(1);
                }
                finally { janela.Close(); }
            });
            repo.Rodar("branch", "--show-current").Should().Be("main");
        }
        finally { dados.Delete(recursive: true); }
    }
}
