using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;

namespace GitStation.App.Tests;

public class LayoutDasGradesTests
{
    [Fact]
    public void Guarda_largura_e_ordem_das_colunas_por_grade_e_reaplica_entre_abas()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-layout-");
        try
        {
            WpfDeTeste.Executar(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                var armazenamento = new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(pasta.FullName), PreferenciasDaJanela.Nome);
                var preferencias = new PreferenciasDaJanelaServico(armazenamento);
                var primeira = Grade();
                var segunda = Grade();
                var projetos = Grade();
                segunda.Columns[2].Visibility = Visibility.Collapsed;
                var layout = new PreferenciasDeColunas(primeira, preferencias, GradeComLayout.Commits, fixas: 1);
                _ = new PreferenciasDeColunas(segunda, preferencias, GradeComLayout.Commits, fixas: 1);
                _ = new PreferenciasDeColunas(projetos, preferencias, GradeComLayout.Projetos, fixas: 1);
                var painel = new StackPanel { Children = { primeira, segunda, projetos } };
                var janela = new Window { Content = painel, Width = 700, Height = 300, ShowActivated = false, Left = -2000 };
                janela.Show();
                try
                {
                    janela.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                    layout.AdicionarMenuAoCabecalho();
                    primeira.Columns[2].DisplayIndex = 1;
                    primeira.Columns[2].Width = new DataGridLength(215);
                    primeira.UpdateLayout();
                    var alca = Visuais.Descendentes(primeira).OfType<Thumb>()
                        .First(t => t.TemplatedParent is DataGridColumnHeader);
                    alca.RaiseEvent(new DragCompletedEventArgs(30, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });

                    var salvo = armazenamento.Carregar().Valor;
                    salvo.ColunasDosCommits.Should().Equal(new ColunaPreferida("data", 215, DataGridLengthUnitType.Pixel),
                        new ColunaPreferida("nome", 1, DataGridLengthUnitType.Star));
                    salvo.ColunasDosProjetos.Should().BeNull();
                    segunda.Columns[2].Visibility.Should().Be(Visibility.Collapsed);
                    segunda.Columns[2].Visibility = Visibility.Visible;
                    segunda.Columns[2].DisplayIndex.Should().Be(1);
                    segunda.Columns[2].Width.Value.Should().Be(215);
                    segunda.Columns[0].CanUserReorder.Should().BeFalse();
                    projetos.Columns[2].DisplayIndex.Should().Be(2);

                    var reaberta = Grade();
                    _ = new PreferenciasDeColunas(reaberta, new PreferenciasDaJanelaServico(armazenamento), GradeComLayout.Commits, fixas: 1);
                    painel.Children.Add(reaberta);
                    janela.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                    reaberta.Columns[2].Width.Value.Should().Be(215);
                    reaberta.Columns[2].DisplayIndex.Should().Be(1);

                    var cabecalho = Visuais.Descendentes(primeira).OfType<DataGridColumnHeader>().First(h => h.Column is not null);
                    var restaurar = (MenuItem)cabecalho.ContextMenu.Items[0];
                    restaurar.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    primeira.Columns[2].DisplayIndex.Should().Be(2);
                    segunda.Columns[2].Width.Value.Should().Be(120);
                    armazenamento.Carregar().Valor.ColunasDosCommits.Should().BeNull();
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    static GradePadrao Grade()
    {
        var grade = new GradePadrao { Height = 55 };
        var nome = new DataGridTextColumn { Width = new DataGridLength(1, DataGridLengthUnitType.Star) };
        var data = new DataGridTextColumn { Width = new DataGridLength(120) };
        PreferenciasDeColunas.SetId(nome, "nome");
        PreferenciasDeColunas.SetId(data, "data");
        grade.Columns.Add(new DataGridCheckBoxColumn());
        grade.Columns.Add(nome);
        grade.Columns.Add(data);
        return grade;
    }

    [Fact]
    public void Menu_do_historico_grava_ocultacao_e_preserva_limite_por_largura()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-colunas-historico-");
        try
        {
            WpfDeTeste.Executar(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                var armazenamento = new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(pasta.FullName), PreferenciasDaJanela.Nome);
                var preferencias = new PreferenciasDaJanelaServico(armazenamento);
                var primeira = Grade();
                var segunda = Grade();
                var larga = true;
                var layout = new PreferenciasDeColunas(primeira, preferencias, GradeComLayout.Commits, fixas: 1);
                var layoutDaSegunda = new PreferenciasDeColunas(segunda, preferencias, GradeComLayout.Commits, fixas: 1);
                layout.AdicionarMenuAoCabecalho(_ => true);
                layoutDaSegunda.AdicionarMenuAoCabecalho(id => id != "data" || larga);
                var janela = new Window { Content = new StackPanel { Children = { primeira, segunda } },
                    Width = 650, Height = 200, ShowActivated = false, Left = -3000 };
                janela.Show();
                try
                {
                    janela.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                    var cabecalho = Visuais.Descendentes(primeira).OfType<DataGridColumnHeader>().First(h => h.Column is not null);
                    var menu = cabecalho.ContextMenu;
                    menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                    var mostrarData = (MenuItem)menu.Items[1];
                    mostrarData.IsChecked.Should().BeTrue();
                    mostrarData.IsChecked = false;
                    mostrarData.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    primeira.Columns[2].Visibility.Should().Be(Visibility.Collapsed);
                    segunda.Columns[2].Visibility.Should().Be(Visibility.Collapsed);
                    armazenamento.Carregar().Valor.ColunasDosCommits!.Single(p => p.Id == "data").Oculta.Should().BeTrue();
                    armazenamento.Carregar().Valor.ColunasDosProjetos.Should().BeNull();

                    larga = false;
                    ((MenuItem)menu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    primeira.Columns[2].Visibility.Should().Be(Visibility.Visible);
                    segunda.Columns[2].Visibility.Should().Be(Visibility.Collapsed);
                    larga = true;
                    layoutDaSegunda.AtualizarVisibilidade();
                    segunda.Columns[2].Visibility.Should().Be(Visibility.Visible);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    static EtiquetaVisual E(string texto) => new(texto, TomDeCor.Amarelo);

    [Fact]
    public void Situacao_com_ate_duas_etiquetas_fica_inteira()
    {
        IReadOnlyList<EtiquetaVisual> etiquetas = [E("rebase em andamento"), E("1 alterado")];

        EtiquetaVisual.Resumir(etiquetas, 2).Should().Equal(etiquetas);
    }

    [Fact]
    public void Situacao_com_mais_de_duas_mostra_as_primeiras_e_um_contador_neutro()
    {
        var resumo = EtiquetaVisual.Resumir([E("a"), E("b"), E("c"), E("d")], 2);

        resumo.Select(e => e.Texto).Should().Equal("a", "b", "+2");
        resumo[^1].Tom.Should().Be(TomDeCor.Neutro);
    }

    [Theory]
    [InlineData(600, false, false)]
    [InlineData(800, false, true)]
    [InlineData(1000, true, true)]
    public void Historico_esconde_branches_e_referencias_em_painel_estreito(double largura, bool branches, bool referencias) =>
        ColunasDoHistorico.Visiveis(largura).Should().Be((branches, referencias));

    [Theory]
    [InlineData(true, 1280, true)]
    [InlineData(true, 1000, false)]
    [InlineData(false, 1600, false)]
    public void Coluna_pasta_depende_da_escolha_e_da_largura(bool preferida, double largura, bool visivel) =>
        PreferenciasDaJanela.PastaVisivel(preferida, largura).Should().Be(visivel);

    [Theory]
    [InlineData(2, 500, 120)]
    [InlineData(5, 500, 200)]
    [InlineData(500, 500, 200)]
    [InlineData(500, 280, 120)]
    public void Historico_de_arquivo_reserva_espaco_para_o_diff(int commits, double disponivel, double altura) =>
        JanelaHistoricoDoArquivo.AlturaInicialDaLista(commits, 32, disponivel, 120).Should().Be(altura);
}
