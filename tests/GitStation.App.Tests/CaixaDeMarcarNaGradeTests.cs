using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Armazenamento;
using GitStation.Core.Historico;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>Caixa de marcar dentro das grades: visual do tema e um clique só para marcar, também numa linha não selecionada.</summary>
public sealed class CaixaDeMarcarNaGradeTests
{
    [Fact]
    public void Caixa_da_grade_segue_o_tema_e_nenhuma_grade_usa_DataGridCheckBoxColumn()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var implicito = (Style)Application.Current.FindResource(typeof(CheckBox));
            var estilo = (Style?)Application.Current.FindResource("Grade.CaixaDeMarcar");
            while (estilo is not null && estilo != implicito) estilo = estilo.BasedOn;
            estilo.Should().BeSameAs(implicito, "a caixa da grade parte da caixa do tema");
        });

        // A DataGridCheckBoxColumn mostra a caixa branca nativa do Windows e só alterna no segundo clique.
        var app = Path.Combine(Raiz(), "src", "GitStation.App");
        Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && File.ReadAllText(a).Contains("<DataGridCheckBoxColumn", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Should().BeEmpty();
    }

    [Fact]
    public void Um_clique_na_caixa_de_uma_linha_nao_selecionada_marca_o_commit()
    {
        var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComJanelaDeCherryPick(repo, async grade =>
        {
            grade.SelectedIndex = 0;
            await Ocioso(grade);
            var linha = (LinhaDeCommit)grade.Items[1];
            var caixa = Caixa(grade, 1);
            linha.Marcado.Should().BeFalse();
            caixa.IsHitTestVisible.Should().BeTrue("o clique chega direto na caixa, sem passar pela edição da célula");

            // O mouse de verdade não dá para simular: os eventos vão para a caixa como o clique iria, e o clique dela marca.
            caixa.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            caixa.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            await Ocioso(grade);
            Caixa(grade, 1).Should().BeSameAs(caixa, "a célula não entra em edição nem recria a caixa no meio do clique");
            ((IToggleProvider)new CheckBoxAutomationPeer(caixa).GetPattern(PatternInterface.Toggle)).Toggle();

            linha.Marcado.Should().BeTrue("um clique basta, sem selecionar a linha antes");
            ((LinhaDeCommit)grade.Items[0]).Marcado.Should().BeFalse();
        });
    }

    [Fact]
    public void Espaco_alterna_as_linhas_selecionadas_e_duplo_clique_na_caixa_nao_desfaz()
    {
        var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComJanelaDeCherryPick(repo, async grade =>
        {
            grade.SelectedItems.Clear();
            grade.SelectedItems.Add(grade.Items[0]);
            grade.SelectedItems.Add(grade.Items[1]);
            var espaco = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(grade)!, 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            grade.RaiseEvent(espaco);
            grade.Items.Cast<LinhaDeCommit>().Take(2).Should().OnlyContain(l => l.Marcado);

            var caixa = Caixa(grade, 0);
            caixa.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = caixa });
            await Ocioso(grade);
            ((LinhaDeCommit)grade.Items[0]).Marcado.Should().BeTrue("o duplo clique na caixa já alternou por clique; a grade não alterna de novo");
        });
    }

    static CheckBox Caixa(DataGrid grade, int indice)
    {
        grade.ScrollIntoView(grade.Items[indice]);
        grade.UpdateLayout();
        var linha = (DataGridRow)grade.ItemContainerGenerator.ContainerFromIndex(indice);
        return Visuais.Descendentes(linha).OfType<CheckBox>().Single();
    }

    static Task Ocioso(DispatcherObject alvo) => alvo.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    [Fact]
    public void Divisoria_aumenta_a_lista_de_arquivos_e_a_de_commits()
    {
        ComJanelaDeCherryPick(RepositorioDescartavel.Criar(), commits =>
        {
            var janela = Window.GetWindow(commits);
            var arquivos = Visuais.Descendentes(janela).OfType<GradePadrao>().Single(g => g.Name == "GradeArquivos");
            var divisoria = Visuais.Descendentes(janela).OfType<GridSplitter>().Single(g => g.Name == "DivisoriaDoHistorico");
            var alturaInicialDosCommits = commits.ActualHeight;
            var alturaInicialDosArquivos = arquivos.ActualHeight;

            Arrastar(-40);
            commits.ActualHeight.Should().BeLessThan(alturaInicialDosCommits);
            arquivos.ActualHeight.Should().BeGreaterThan(alturaInicialDosArquivos);

            Arrastar(80);
            commits.ActualHeight.Should().BeGreaterThan(alturaInicialDosCommits);
            arquivos.ActualHeight.Should().BeLessThan(alturaInicialDosArquivos);
            return Task.CompletedTask;

            void Arrastar(double distancia)
            {
                divisoria.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                divisoria.RaiseEvent(new DragDeltaEventArgs(0, distancia) { RoutedEvent = Thumb.DragDeltaEvent });
                divisoria.RaiseEvent(new DragCompletedEventArgs(0, distancia, false) { RoutedEvent = Thumb.DragCompletedEvent });
                janela.UpdateLayout();
            }
        });
    }

    static void ComJanelaDeCherryPick(RepositorioDescartavel repo, Func<GradePadrao, Task> verificar)
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-caixa-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(new ModoDeInicio(false, null, repo.Raiz), new PastaDeDados(dados.FullName));
                var projetos = servicos.GetRequiredService<IProjetos>();
                foreach (var p in projetos.Todos) projetos.Marcar(p.Caminho, true);
                projetos.Marcados.Should().ContainSingle(p => p.Caminho == repo.Caminho, "o modo cherry-pick abre os projetos marcados");
                var janela = servicos.GetRequiredService<JanelaCherryPick>();
                janela.ShowActivated = janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    var grade = Visuais.Descendentes(janela).OfType<GradePadrao>().Single(g => g.Name == "GradeCommits");
                    for (var i = 0; i < 200 && grade.Items.Count < 2; i++) await Task.Delay(25);
                    grade.Items.Count.Should().BeGreaterThanOrEqualTo(2);
                    await verificar(grade);
                }
                finally { janela.Close(); }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
            Descartar(repo);
        }
    }

    // O git que a janela dispara em segundo plano (sugestões de branches, contagens) pode segurar a pasta por um instante depois de fechar.
    static void Descartar(RepositorioDescartavel repo)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                repo.Dispose();
                return;
            }
            catch (IOException) when (tentativa < 40) { Thread.Sleep(100); }
            catch (UnauthorizedAccessException) when (tentativa < 40) { Thread.Sleep(100); }
        }
    }

    static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new DirectoryNotFoundException("GitStation.sln não encontrado acima da pasta dos testes.");
    }
}
