using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Armazenamento;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>
/// O cabeçalho de toda <see cref="GradePadrao"/> vai até a borda, também acima da barra de rolagem vertical, sem mudar a largura
/// das colunas. Todas as grades do app (projetos, branches, histórico, arquivos do commit) são GradePadrao.
/// </summary>
public sealed class CantoDoCabecalhoDaGradeTests
{
    [Fact]
    public void Cabecalho_ocupa_a_coluna_da_barra_e_as_colunas_mantem_a_largura()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var grade = new GradePadrao { ItemsSource = Enumerable.Range(0, 200).Select(i => new { Nome = $"item {i}" }).ToList() };
            // O tema não é aplicado no teste: o fundo do cabeçalho vem da própria grade.
            grade.Resources["Grade.FundoDoCabecalho"] = new SolidColorBrush(Color.FromArgb(40, 255, 0, 0));
            grade.Columns.Add(new DataGridTextColumn { Header = "Nome", Binding = new System.Windows.Data.Binding("Nome"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            var janela = new Window { Content = grade, Width = 400, Height = 300, Left = -3000, ShowActivated = false, ShowInTaskbar = false };
            janela.Show();
            try
            {
                await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var cabecalho = Visuais.Descendentes(grade).OfType<DataGridColumnHeadersPresenter>().Single();
                var area = (Grid)VisualTreeHelper.GetParent(cabecalho);
                var barra = Visuais.Descendentes(grade).OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
                barra.ActualWidth.Should().BeGreaterThan(0, "com 200 linhas a barra vertical aparece");

                (Grid.GetColumn(cabecalho) + Grid.GetColumnSpan(cabecalho)).Should().Be(area.ColumnDefinitions.Count, "o cabeçalho vai até a borda");
                var fimDoCabecalho = cabecalho.TranslatePoint(new Point(cabecalho.ActualWidth, 0), grade).X;
                var fimDaBarra = barra.TranslatePoint(new Point(barra.ActualWidth, 0), grade).X;
                fimDoCabecalho.Should().BeApproximately(fimDaBarra, 0.5);
                var semBarra = grade.ActualWidth - grade.BorderThickness.Left - grade.BorderThickness.Right - barra.ActualWidth;
                grade.Columns[0].ActualWidth.Should().BeApproximately(semBarra, 1, "a coluna em estrela não passa para baixo da barra");

                // A cor fica numa camada só, a do preenchimento, que vai de uma borda à outra: o fundo é translúcido, e cor também em
                // cada coluna deixava o trecho acima da barra mais claro que o resto.
                var cabecalhos = Visuais.Descendentes(cabecalho).OfType<DataGridColumnHeader>().ToList();
                var preenchimento = cabecalhos.Single(c => c.Column is null);
                preenchimento.Background.Should().BeSameAs(grade.FindResource("Grade.FundoDoCabecalho"));
                FimVisivelDoPreenchimento(cabecalho, grade).Should().BeApproximately(fimDaBarra, 0.5);
                cabecalhos.Where(c => c.Column is not null).Select(c => (c.Background as SolidColorBrush)?.Color.A).Should().AllBeEquivalentTo((byte?)0);
            }
            finally
            {
                janela.Close();
            }
        });
    }

    /// <summary>
    /// Onde a cor do cabeçalho de preenchimento termina na tela. O ActualWidth dele não serve: o painel das colunas guarda a maior
    /// largura já arranjada (a janela que encolhe deixa o preenchimento mais largo que o cabeçalho), e o que aparece é cortado pelo
    /// recorte do próprio cabeçalho.
    /// </summary>
    static double FimVisivelDoPreenchimento(DataGridColumnHeadersPresenter cabecalho, FrameworkElement grade)
    {
        var preenchimento = Visuais.Descendentes(cabecalho).OfType<DataGridColumnHeader>().Single(c => c.Column is null);
        var fim = preenchimento.TranslatePoint(new Point(preenchimento.ActualWidth, 0), cabecalho).X;
        if (LayoutInformation.GetLayoutClip(cabecalho) is { } recorte) fim = Math.Min(fim, recorte.Bounds.Right);
        else if (cabecalho.ClipToBounds) fim = Math.Min(fim, cabecalho.ActualWidth);
        return cabecalho.TranslatePoint(new Point(fim, 0), grade).X;
    }

    [Fact]
    public void No_historico_de_commits_o_cabecalho_vai_ate_a_borda_com_a_barra_de_rolagem()
    {
        var repo = RepositorioDescartavel.Criar();
        for (var i = 0; i < 40; i++) repo.Commitar($"a{i}.txt", $"{i}\n", $"Commit {i}");
        var dados = Directory.CreateTempSubdirectory("gitstation-canto-historico-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(new ModoDeInicio(false, null, repo.Raiz), new PastaDeDados(dados.FullName));
                var projetos = servicos.GetRequiredService<IProjetos>();
                foreach (var p in projetos.Todos) projetos.Marcar(p.Caminho, true);
                var janela = servicos.GetRequiredService<JanelaCherryPick>();
                janela.ShowActivated = janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -3000;
                janela.Height = 700;
                // Numa tela de 1024 px (a do runner do CI) o CabeNaTela encolhe a janela no Loaded, depois do primeiro layout a
                // 1280. O preenchimento guarda a largura maior, e quem limita a cor à borda é o recorte do cabeçalho.
                janela.Loaded += (_, _) => janela.Width = 1008;
                janela.Show();
                try
                {
                    var grade = Visuais.Descendentes(janela).OfType<GradePadrao>().Single(g => g.Name == "GradeCommits");
                    for (var i = 0; i < 200 && grade.Items.Count < 40; i++) await Task.Delay(25);
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var barra = Visuais.Descendentes(grade).OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
                    barra.ActualWidth.Should().BeGreaterThan(0, "com 40 commits a grade rola");
                    var cabecalho = Visuais.Descendentes(grade).OfType<DataGridColumnHeadersPresenter>().Single();
                    var fimDaBarra = barra.TranslatePoint(new Point(barra.ActualWidth, 0), grade).X;
                    cabecalho.TranslatePoint(new Point(cabecalho.ActualWidth, 0), grade).X.Should().BeApproximately(fimDaBarra, 0.5);
                    FimVisivelDoPreenchimento(cabecalho, grade).Should().BeApproximately(fimDaBarra, 0.5, "o preenchimento colorido vai até a borda");
                }
                finally { janela.Close(); }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
            for (var tentativa = 0; ; tentativa++)
            {
                try { repo.Dispose(); break; }
                catch (IOException) when (tentativa < 40) { Thread.Sleep(100); }
                catch (UnauthorizedAccessException) when (tentativa < 40) { Thread.Sleep(100); }
            }
        }
    }
}
