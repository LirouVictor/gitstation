using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>A janela principal com as opções de layout ligadas ao abrir e desligadas ao vivo: volta à tela de sempre.</summary>
public sealed class LayoutOpcionalNaJanelaTests
{
    [Fact]
    public void Opcoes_ligadas_mudam_a_tela_e_desligadas_ela_volta_ao_padrao()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-layout-opcional-");
        try
        {
            new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(dados.FullName), PreferenciasDeAparencia.Nome)
                .Salvar(new PreferenciasDeAparencia { BarraDeAcoesFlutuante = true, AgruparProjetosPorGrupo = true, SaidaEmFaixa = true })
                .EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                    janela.BarraDePilulas.Parent.Should().BeSameAs(janela.HospedeDaBarraFlutuante);
                    janela.BarraDePilulas.SempreComNome.Should().BeTrue();
                    janela.RetomarLote.Parent.Should().BeSameAs(janela.ContadorFlutuante);
                    janela.AcoesDosProjetos.Visibility.Should().Be(Visibility.Collapsed);
                    janela.Grade.Items.GroupDescriptions.Should().ContainSingle();
                    janela.ColunaUltimoCommit.Visibility.Should().Be(Visibility.Visible);
                    (janela.ColunaProjeto.MinWidth, janela.ColunaSituacao.MinWidth).Should().Be((165, 200), "o nome e as etiquetas cabem");
                    // Larguras padrão: o Projeto ganha o que o Último commit cede (o assunto corta com reticências; o nome não deve),
                    // e a Situação fica como estava. As larguras medidas com dados de exemplo são conferidas na galeria.
                    // O Width em estrela vira a largura dividida (ColunasEmEstrela): o peso de partida é o que fica.
                    var colunas = janela.ColunasDaGrade;
                    (colunas.Peso(janela.ColunaProjeto), colunas.Peso(janela.ColunaSituacao), colunas.Peso(janela.ColunaUltimoCommit)).Should().Be((1.6, 1.9, 1.4));
                    var modelo = (JanelaPrincipalViewModel)janela.DataContext;
                    (modelo.Saida.EmFaixa, modelo.Saida.Recolhida).Should().Be((true, true));
                    if (modelo.Saida.AlturaDisponivel > 0) janela.FaixaDaSaida.Visibility.Should().Be(Visibility.Visible);
                    // A Saída conta com a altura da barra, mas, sem projeto marcado (barra escondida), as linhas usam o pé inteiro:
                    // nada de faixa vazia entre a última linha e a Saída. Com a barra, véu e folga têm a mesma altura (galeria).
                    modelo.Saida.FolgaDaGrade.Should().BeGreaterThan(0);
                    janela.BarraFlutuante.Visibility.Should().Be(Visibility.Collapsed);
                    janela.VeuDaBarraFlutuante.Height.Should().Be(0);

                    servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with
                    {
                        BarraDeAcoesFlutuante = false, AgruparProjetosPorGrupo = false, SaidaEmFaixa = false,
                    });
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                    janela.BarraDePilulas.Parent.Should().NotBeSameAs(janela.HospedeDaBarraFlutuante);
                    janela.BarraDePilulas.SempreComNome.Should().BeFalse();
                    janela.RetomarLote.Parent.Should().BeSameAs(janela.ResumoDosProjetos);
                    janela.AcoesDosProjetos.Visibility.Should().Be(Visibility.Visible);
                    janela.BarraFlutuante.Visibility.Should().Be(Visibility.Collapsed);
                    janela.Grade.Items.GroupDescriptions.Should().BeEmpty();
                    janela.ColunaUltimoCommit.Visibility.Should().Be(Visibility.Visible, "Último commit não depende das opções");
                    janela.FaixaDaSaida.Visibility.Should().Be(Visibility.Collapsed);
                    modelo.Saida.FolgaDaGrade.Should().Be(0);
                    janela.VeuDaBarraFlutuante.Height.Should().Be(0);
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    [Fact]
    public void Barra_flutuante_so_reserva_o_pe_da_grade_com_projeto_marcado()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-folga-flutuante-");
        try
        {
            foreach (var pasta in new[] { "loja-core", "loja-web" })
                Directory.CreateDirectory(Path.Combine(dados.FullName, "projetos", pasta, ".git"));
            new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(dados.FullName), PreferenciasDeAparencia.Nome)
                .Salvar(new PreferenciasDeAparencia { BarraDeAcoesFlutuante = true, SaidaEmFaixa = true })
                .EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Path.Combine(dados.FullName, "projetos")]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var modelo = (JanelaPrincipalViewModel)janela.DataContext;
                    modelo.Saida.FolgaDaGrade.Should().BeGreaterThan(0);
                    (janela.VeuDaBarraFlutuante.Height, MargemDasLinhas(janela)).Should().Be((0, 0));

                    modelo.Grade.Visiveis[0].Marcado = true;
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    janela.VeuDaBarraFlutuante.Height.Should().Be(modelo.Saida.FolgaDaGrade).And.BeGreaterThan(0);
                    MargemDasLinhas(janela).Should().Be(modelo.Saida.FolgaDaGrade);

                    modelo.Grade.Visiveis[0].Marcado = false;
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    (janela.VeuDaBarraFlutuante.Height, MargemDasLinhas(janela)).Should().Be((0, 0));
                    modelo.Saida.FolgaDaGrade.Should().BeGreaterThan(0, "a Saída não pula a cada marcação");
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }

        static double MargemDasLinhas(Modulos.JanelaPrincipal.JanelaPrincipal janela) =>
            Controles.Visuais.Descendentes(janela.Grade).OfType<ScrollContentPresenter>().First().Content is FrameworkElement linhas
                ? linhas.Margin.Bottom : -1;
    }

    [Fact]
    public void Cabecalho_de_grupo_aparece_na_UI_Automation_e_expande_e_recolhe()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-grupo-uia-");
        try
        {
            // Basta a pasta .git para a descoberta por pasta: o grupo aparece mesmo sem repositório de verdade.
            foreach (var pasta in new[] { "web/loja-core", "web/loja-web", "framework/framework-core" })
                Directory.CreateDirectory(Path.Combine(dados.FullName, "projetos", pasta, ".git"));
            new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(dados.FullName), PreferenciasDeAparencia.Nome)
                .Salvar(new PreferenciasDeAparencia { AgruparProjetosPorGrupo = true })
                .EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Path.Combine(dados.FullName, "projetos")]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var item = Controles.Visuais.Descendentes(janela.Grade).OfType<GroupItem>()
                        .First(g => g.DataContext is CollectionViewGroup { Name: GrupoDaGrade { Id: "WEB" } });
                    var grupo = (GrupoDaGrade)((CollectionViewGroup)item.DataContext).Name;
                    var par = UIElementAutomationPeer.CreatePeerForElement(item);

                    var expandir = par.GetPattern(PatternInterface.ExpandCollapse).Should().BeAssignableTo<IExpandCollapseProvider>().Subject;
                    par.GetName().Should().Be(grupo.Nome);
                    expandir.ExpandCollapseState.Should().Be(ExpandCollapseState.Expanded);
                    // O botão do cabeçalho é o alvo do foco do grupo (Tab, Enter e Espaço chegam nele).
                    var botao = Controles.Visuais.Descendentes(item).OfType<System.Windows.Controls.Primitives.ToggleButton>().Single(b => b.Name == "HeaderSite");
                    botao.Focusable.Should().BeTrue();
                    KeyboardNavigation.GetAcceptsReturn(botao).Should().BeTrue();
                    // Foco de teclado visível: o contorno do design system, não o pontilhado padrão.
                    botao.FocusVisualStyle.Should().BeSameAs(janela.FindResource("Foco.Contorno"));
                    // Os itens clicáveis da lateral (AcessoPorTeclado) usam o mesmo contorno.
                    janela.CartaoConfiguracoes.FocusVisualStyle.Should().BeSameAs(janela.FindResource(Controles.AcessoPorTeclado.ChaveDoFoco));

                    // Na lateral recolhida, a dica do Fetch automático traz a contagem ("próximo em ...").
                    var fetch = (FrameworkElement)janela.FindName("FetchDoTrilho");
                    var modelo = (JanelaPrincipalViewModel)janela.DataContext;
                    AutomationProperties.GetHelpText(fetch).Should().Be(modelo.TextoDoFetch).And.NotBeEmpty();

                    var regra = (Border)janela.FindName("AtalhoRegraCompacto");
                    var indicadorFetch = (FrameworkElement)janela.FindName("FetchAtivoNoTrilho");
                    var indicadorRegra = (FrameworkElement)janela.FindName("RegraAtivaNoTrilho");
                    var configuracoes = servicos.GetRequiredService<GitStation.Core.Configuracoes.ServicoDeConfiguracoes>();

                    indicadorFetch.Visibility.Should().Be(Visibility.Collapsed);
                    indicadorRegra.Visibility.Should().Be(Visibility.Collapsed);

                    modelo.FetchAutomatico = true;
                    var atual = configuracoes.Atual;
                    var alinhamento = new GitStation.Core.Configuracoes.AlinhamentoDeGrupo { Origens = ["loja-core"], GrupoDestino = "WEB" };
                    var ativa = GitStation.Core.Configuracoes.RegraDeCheckout.Com(true, [alinhamento]);
                    configuracoes.Salvar(atual with { RegraDeCheckout = ativa }).EhOk.Should().BeTrue();
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                    indicadorFetch.Visibility.Should().Be(Visibility.Visible);
                    indicadorRegra.Visibility.Should().Be(Visibility.Visible);
                    ((System.Windows.Media.SolidColorBrush)((Border)fetch).Background).Color.A.Should().Be(0);
                    ((System.Windows.Media.SolidColorBrush)regra.Background).Color.A.Should().Be(0);

                    // Itens clicáveis da lateral: botões com nome na UI Automation (antes, Border sem par: só a janela aparecia).
                    var botoes = Controles.Visuais.Descendentes(janela).OfType<Controles.ItemClicavel>()
                        .Select(UIElementAutomationPeer.CreatePeerForElement)
                        .Where(p => p.GetAutomationControlType() == AutomationControlType.Button && p.IsControlElement() && p.GetPattern(PatternInterface.Invoke) is not null)
                        .Select(p => p.GetName()).ToList();
                    botoes.Should().Contain(["WEB", "Configurações", "Fetch automático"]);
                    botoes.Count(n => n == "WEB").Should().Be(2, "grupo na lateral expandida e no trilho");

                    expandir.Collapse();
                    grupo.Expandido.Should().BeFalse();
                    expandir.ExpandCollapseState.Should().Be(ExpandCollapseState.Collapsed);
                    botao.IsChecked.Should().BeFalse();

                    expandir.Expand();
                    grupo.Expandido.Should().BeTrue();
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    [Fact]
    public void Fetch_automatico_segue_o_intervalo_das_configuracoes_e_reagenda_ao_mudar()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-fetch-intervalo-");
        try
        {
            WpfDeTeste.ExecutarAsync(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var modelo = servicos.GetRequiredService<JanelaPrincipalViewModel>();
                var configuracoes = servicos.GetRequiredService<GitStation.Core.Configuracoes.ServicoDeConfiguracoes>();

                modelo.FetchAutomatico = true;
                modelo.IntervaloDoFetch.Should().Be(TimeSpan.FromMinutes(configuracoes.Atual.Git.FetchMinutos));
                modelo.TextoDoFetch.Should().Be($"próximo em {configuracoes.Atual.Git.FetchMinutos} min");

                var antes = DateTimeOffset.UtcNow;
                configuracoes.Salvar(configuracoes.Atual with { Git = configuracoes.Atual.Git with { FetchMinutos = 2 } }).EhOk.Should().BeTrue();

                modelo.IntervaloDoFetch.Should().Be(TimeSpan.FromMinutes(2));
                modelo.ProximoFetch.Should().BeOnOrAfter(antes.AddMinutes(2)).And.BeOnOrBefore(DateTimeOffset.UtcNow.AddMinutes(2));
                modelo.TextoDoFetch.Should().Be("próximo em 2 min");
                modelo.FracaoDoFetch.Should().BeApproximately(0, 0.01);

                modelo.FetchAutomatico = false;
                modelo.ProximoFetch.Should().BeNull();
                return Task.CompletedTask;
            });
        }
        finally { dados.Delete(recursive: true); }
    }
}
