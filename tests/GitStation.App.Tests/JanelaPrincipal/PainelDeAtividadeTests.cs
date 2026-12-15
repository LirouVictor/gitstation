using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using GitStation.Core.Armazenamento;
using GitStation.Core.Operacoes;
using GitStation.Core.Saida;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class PainelDeAtividadeTests
{
    [Fact]
    public void Abrir_log_mostra_o_lote_escolhido_do_historico_carregado_do_disco()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-log-do-lote-");
        var dados = new PastaDeDados(pasta.FullName);
        try
        {
            var arquivo = new Armazenamento<RegistroDeAtividade[]>(dados, "atividades");
            arquivo.Salvar([Registro("segundo"), Registro("primeiro")]).EhOk.Should().BeTrue();

            WpfDeTeste.Executar(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
                servicos.GetRequiredService<SaidaDeOperacoes>().Escrever("Saída da sessão atual");
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    var atividade = janela.DetalhesDaAtividade;
                    atividade.Resultados.Items.Count.Should().Be(2);
                    atividade.Projetos.SelectedValue = @"C:\exemplo\primeiro";
                    atividade.Resultados.Items.Count.Should().Be(1);
                    janela.VistaLog.IsChecked = true;
                    janela.PainelDoLogDoLote.IsVisible.Should().BeTrue();
                    var documento = janela.LogDoLote.Document;
                    new TextRange(documento.ContentStart, documento.ContentEnd).Text.Should().Contain("Log do primeiro lote")
                        .And.NotContain("Log do segundo lote").And.NotContain("Saída da sessão atual");
                    janela.VistaAtividade.IsChecked = true;
                    atividade.IsVisible.Should().BeTrue();
                    atividade.Projetos.SelectedValue.Should().Be(@"C:\exemplo\primeiro");
                    atividade.Resultados.Items.Count.Should().Be(1);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public void Seletor_de_vistas_e_botao_de_recolher_ficam_no_mesmo_lugar_nas_tres_vistas()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-seletor-de-vistas-");
        var dados = new PastaDeDados(pasta.FullName);
        try
        {
            new Armazenamento<RegistroDeAtividade[]>(dados, "atividades").Salvar([Registro("primeiro")]).EhOk.Should().BeTrue();

            ComJanela(dados, janela =>
            {
                janela.SeletorDeVistas.IsVisible.Should().BeTrue();
                var posicoes = new List<(Point Seletor, Point Recolher)>();
                foreach (var (segmento, corpo) in new (ToggleButton, FrameworkElement)[]
                         { (janela.VistaSaida, janela.PainelDaSaida), (janela.VistaAtividade, janela.DetalhesDaAtividade), (janela.VistaLog, janela.PainelDoLogDoLote) })
                {
                    segmento.IsChecked = true;
                    janela.UpdateLayout();
                    corpo.IsVisible.Should().BeTrue();
                    new[] { janela.VistaSaida, janela.VistaAtividade, janela.VistaLog }.Count(v => v.IsChecked == true).Should().Be(1);
                    segmento.IsChecked.Should().BeTrue();
                    posicoes.Add((janela.SeletorDeVistas.TranslatePoint(new(), janela), janela.BotaoSaida.TranslatePoint(new(), janela)));
                }
                posicoes.Should().AllSatisfy(p => p.Should().Be(posicoes[0]));
                janela.VistaLog.IsChecked = false;
                janela.VistaLog.IsChecked.Should().BeTrue("clicar no segmento marcado mantém a vista");
                janela.BotaoSaida.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                janela.PainelDoLogDoLote.IsVisible.Should().BeFalse("recolhido, só o cabeçalho fica à vista");
                janela.VistaLog.IsChecked = false;
                janela.PainelDoLogDoLote.IsVisible.Should().BeTrue("clicar na vista atual com o painel recolhido abre o painel");
                System.Windows.Automation.AutomationProperties.GetName(janela.VistaLog).Should().NotBeEmpty();
                // Consoles com canto concêntrico ao painel (8 px, console 4 px para dentro) e o texto transparente dentro da moldura.
                janela.MolduraDaSaida.CornerRadius.Should().Be(new CornerRadius(4));
                janela.MolduraDoLog.CornerRadius.Should().Be(new CornerRadius(4));
                janela.CampoDaSaida.Background.Should().Be(System.Windows.Media.Brushes.Transparent);
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public void Sem_operacoes_abre_na_Atividade_com_o_segmento_Log_desabilitado()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-seletor-sem-log-");
        var dados = new PastaDeDados(pasta.FullName);
        try
        {
            ComJanela(dados, janela =>
            {
                janela.SeletorDeVistas.IsVisible.Should().BeTrue();
                janela.VistaAtividade.IsChecked.Should().BeTrue("o painel abre na Atividade");
                janela.VistaLog.IsEnabled.Should().BeFalse();
                janela.BotaoSaida.IsVisible.Should().BeTrue();
                // Depois de um clique, nem o Log detalhado nem o cabeçalho de grupo ficam com o destaque de foco: só o teclado mostra.
                janela.LogDetalhado.FocusVisualStyle.Should().BeSameAs(janela.FindResource("Foco.Pilula"));
                foreach (var estilo in new[] { janela.LogDetalhado.Style, (Style)janela.FindResource("CabecalhoDeGrupoDaGrade") })
                    ((ControlTemplate)estilo.Setters.OfType<Setter>().Single(s => s.Property == Control.TemplateProperty).Value).Triggers
                        .OfType<Trigger>().Should().NotContain(t => t.Property == UIElement.IsKeyboardFocusedProperty);
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public void Enter_na_linha_abre_o_log_daquela_operacao()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-enter-log-");
        var dados = new PastaDeDados(pasta.FullName);
        try
        {
            new Armazenamento<RegistroDeAtividade[]>(dados, "atividades").Salvar([Registro("segundo"), Registro("primeiro")]).EhOk.Should().BeTrue();
            ComJanela(dados, janela =>
            {
                var atividade = janela.DetalhesDaAtividade;
                janela.VistaAtividade.IsChecked = true;
                atividade.Resultados.SelectedIndex = 1;
                atividade.Resultados.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(janela)!, 0, System.Windows.Input.Key.Enter) { RoutedEvent = UIElement.KeyDownEvent });

                janela.PainelDoLogDoLote.IsVisible.Should().BeTrue();
                var documento = janela.LogDoLote.Document;
                new TextRange(documento.ContentStart, documento.ContentEnd).Text.Should().Contain("Log do primeiro lote").And.NotContain("segundo");
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("Fetch", Wpf.Ui.Controls.SymbolRegular.ArrowSync24, Controles.TomDeCor.Azul)]
    [InlineData("Push", Wpf.Ui.Controls.SymbolRegular.ArrowUpload24, Controles.TomDeCor.Destaque)]
    [InlineData("Limpeza de branches", Wpf.Ui.Controls.SymbolRegular.BranchFork24, Controles.TomDeCor.Roxo)]
    [InlineData("Branch cleanup", Wpf.Ui.Controls.SymbolRegular.BranchFork24, Controles.TomDeCor.Roxo)]
    [InlineData("Pull com stash", Wpf.Ui.Controls.SymbolRegular.ArrowSyncCircle24, Controles.TomDeCor.Azul)]
    [InlineData("Git Doctor", Wpf.Ui.Controls.SymbolRegular.Wrench24, Controles.TomDeCor.Neutro)]
    public void Operacao_usa_o_icone_e_a_cor_da_pilula_dela(string operacao, Wpf.Ui.Controls.SymbolRegular icone, Controles.TomDeCor tom) =>
        Modulos.JanelaPrincipal.ApresentacaoDaAtividade.Aparencia(operacao).Should().Be((icone, tom));

    static void ComJanela(PastaDeDados dados, Action<Modulos.JanelaPrincipal.JanelaPrincipal> conferir) => WpfDeTeste.Executar(() =>
    {
        WpfDeTeste.CarregarRecursosDoApp();
        using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
        var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
        janela.ShowActivated = false;
        janela.ShowInTaskbar = false;
        janela.WindowStartupLocation = WindowStartupLocation.Manual;
        janela.Left = -3000;
        janela.Show();
        try { conferir(janela); }
        finally { janela.Close(); }
    });

    static RegistroDeAtividade Registro(string lote) =>
        new("Fetch", 1, 1, 0, 0, false, DateTimeOffset.Now, "== Fetch: 1 ok ==")
        {
            Linhas = [new(lote, Situacao.Ok, "Atualizado") { Caminho = @"C:\exemplo\" + lote }],
            Log = [new(DateTime.Now, $"Log do {lote} lote", TipoDeLinha.Comando)],
        };
}
