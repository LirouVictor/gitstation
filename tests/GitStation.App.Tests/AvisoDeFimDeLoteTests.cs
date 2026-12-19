using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.App.Tema;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

public sealed class AvisoDeFimDeLoteTests
{
    static readonly Projeto _projeto = new("loja-core", @"C:\projetos\loja-core");

    [Fact]
    public void Mostra_sucesso_do_cherry_pick_na_janela_secundaria()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-aviso-lote-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                servicos.GetRequiredService<IServicoDeTema>().Iniciar();
                var principal = servicos.GetRequiredService<GitStation.App.Modulos.JanelaPrincipal.JanelaPrincipal>();
                var janela = servicos.GetRequiredService<JanelaCherryPick>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -2000;
                janela.Show();
                try
                {
                    var item = new ItemDoLote<ResultadoDeCherryPick>(_projeto, ResultadoDoProjeto<ResultadoDeCherryPick>.Ok(new(1, 0, 0)));
                    var resumo = new ResumoDoLote<ResultadoDeCherryPick>("Cherry-pick", [item], false);
                    await servicos.GetRequiredService<DialogosComResumoNaSaida>().MostrarResumoAsync(resumo);
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                    var apresentador = (SnackbarPresenter)janela.Template.FindName("PART_Avisos", janela);
                    var aviso = apresentador.Content.Should().BeOfType<Snackbar>().Subject;
                    aviso.Title.Should().Be("Cherry-pick");
                    aviso.Content.Should().Be("1 commit aplicado");
                    aviso.Appearance.Should().Be(ControlAppearance.Success);
                    aviso.ApplyTemplate();
                    var cartao = (Border)aviso.Template.FindName("CartaoDoAviso", aviso);
                    var icone = (SymbolIcon)aviso.Template.FindName("IconeDoAviso", aviso);
                    foreach (var (aparencia, simbolo, cor) in new[]
                    {
                        (ControlAppearance.Success, SymbolRegular.CheckmarkCircle16, "Tema.Verde"),
                        (ControlAppearance.Caution, SymbolRegular.Warning16, "Tema.Amarelo"),
                        (ControlAppearance.Danger, SymbolRegular.ErrorCircle16, "Tema.Vermelho"),
                        (ControlAppearance.Secondary, SymbolRegular.Info16, "Tema.TextoFraco")
                    })
                    {
                        aviso.Appearance = aparencia;
                        icone.Symbol.Should().Be(simbolo);
                        ((SolidColorBrush)icone.Foreground).Color.Should().Be(((SolidColorBrush)janela.FindResource(cor)).Color);
                        cartao.Background.Should().BeSameAs(janela.FindResource("Tema.Painel"));
                        cartao.BorderThickness.Should().Be(new Thickness(1));
                    }

                    var fechar = (Wpf.Ui.Controls.Button)aviso.Template.FindName("FecharAviso", aviso);
                    fechar.Command.Execute(fechar.CommandParameter);
                    aviso.IsShown.Should().BeFalse();
                }
                finally
                {
                    janela.Close();
                    principal.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    [Fact]
    public void Distingue_fila_pausada_e_lote_com_aviso()
    {
        var item = ResultadoDoProjeto<ResultadoDaFila>.Falha(new Erro("Conflito"), new(1, 0, true));
        var fila = AvisoDeFimDeLote.De(new ResumoDoLote<ResultadoDaFila>("Fila de cherry-pick", [new(_projeto, item)], true));
        fila.Aparencia.Should().Be(ControlAppearance.Danger);
        fila.Texto.Should().Contain("Fila pausada").And.Contain("1 commit aplicado");

        var outro = AvisoDeFimDeLote.De(new ResumoDoLote<string>("Checkout", [new(_projeto, ResultadoDoProjeto<string>.Aviso("pendências"))], false));
        outro.Aparencia.Should().Be(ControlAppearance.Caution);
        outro.Texto.Should().Contain("1 com aviso");
    }
}
