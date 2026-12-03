using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.Core.Armazenamento;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class PreviaDoPushTests
{
    [Fact]
    public void Mostra_branch_longa_destino_e_motivo_do_projeto_ignorado_sem_rolagem_horizontal()
    {
        using var repo = RepositorioDescartavel.Criar();
        var branch = "feature/" + string.Concat(Enumerable.Repeat("ajuste-validacao-pedidos-", 5)) + "final";
        repo.Rodar("switch", "-c", branch);
        var pasta = Directory.CreateTempSubdirectory("gitstation-previa-push-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                var previa = await servicos.GetRequiredService<PushEmLote>().ListarAsync([repo.ComoProjeto("loja-core")]);
                previa.Should().ContainSingle().Which.Destino.Should().Be($"origin/{branch} (nova branch)");
                var ignorado = new PreviaDePush(new Projeto("loja-web", @"C:\projetos\loja-web"), "", false, 0, 0, true, "sem branch atual");
                var janela = servicos.GetRequiredService<JanelaDeFormulario>();
                janela.Receber(AcoesDeCommitEPush.PedidoDePush([.. previa, ignorado]) with { Largura = 480, Altura = 650 });
                janela.ShowActivated = janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -2000;
                janela.Show();
                try
                {
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    ConferirPrevia(janela, branch);
                    ConferirOpcoes(janela);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    static void ConferirPrevia(Window janela, string branch)
    {
        var lista = Visuais.Descendentes(janela).OfType<ListBox>().Single();
        ScrollViewer.GetHorizontalScrollBarVisibility(lista).Should().Be(ScrollBarVisibility.Disabled);
        var textos = Visuais.Descendentes(lista).OfType<TextBlock>().ToArray();
        textos.Select(t => t.Text).Should().Contain("loja-core").And.Contain("loja-web").And.Contain("Ignorado · sem branch atual");
        var destino = textos.Single(t => t.Text == $"Destino · origin/{branch} (nova branch)");
        destino.TextWrapping.Should().Be(TextWrapping.Wrap);
        destino.ActualHeight.Should().BeGreaterThan(destino.FontSize * 2);
        textos.Count(t => t.IsVisible && t.Text.EndsWith(" à frente", StringComparison.Ordinal)).Should().Be(1);
    }

    static void ConferirOpcoes(JanelaDeFormulario janela)
    {
        var elementos = Visuais.Descendentes(janela).ToArray();
        var forcar = elementos.OfType<CheckBox>().Single(c => Equals(c.Content, "Forçar com --force-with-lease"));
        var publicar = elementos.OfType<CheckBox>().Single(c => Equals(c.Content, "Publicar branches novas no origin"));
        forcar.IsChecked.Should().BeFalse();
        publicar.IsChecked.Should().BeFalse();
        forcar.ToolTip.Should().BeNull();
        elementos.OfType<TextBlock>().Should().ContainSingle(t => t.Text == "Use após rebase ou amend. O push forçado pede confirmação.");
        var confirmar = elementos.OfType<Button>().Single(b => Equals(b.Content, "Push"));
        confirmar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var resposta = janela.Resultado.Should().BeOfType<RespostaDeFormulario>().Subject;
        resposta.Caixa("publicar").Should().BeFalse();
        resposta.Caixa("forcar").Should().BeFalse();
    }
}
