using System.Windows;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>A janela real com a leitura do Git retida: o que aparece vem só da montagem da tela.</summary>
public sealed partial class PainelDeHistoricoTests
{
    [Fact]
    public void Lado_a_lado_abre_com_o_painel_ativo_e_monta_uma_grade_por_vez()
    {
        ComJanelaDeCincoPaineis(ladoALado: true, async (janela, git) =>
        {
            var paineis = janela.Modelo.Paineis;
            Grades(janela, "GradeCommits").Select(g => g.DataContext == paineis[2]).Should().Equal(true);
            var anterior = GradesMontadas(janela);
            var maiorSalto = anterior;
            void Contar(object? sender, DispatcherHookEventArgs e)
            {
                var agora = GradesMontadas(janela);
                (maiorSalto, anterior) = (Math.Max(maiorSalto, agora - anterior), agora);
            }
            janela.Dispatcher.Hooks.OperationCompleted += Contar;
            try { await EsperarAsync(() => GradesMontadas(janela) == 2 * paineis.Count); }
            finally { janela.Dispatcher.Hooks.OperationCompleted -= Contar; }

            maiorSalto.Should().Be(1, "montar as grades de todos os painéis na mesma operação prende a tela");
            Montados(janela).SequenceEqual(paineis).Should().BeTrue();
            git.Lidos.Should().Be(2, "montar a tela não espera nem dispara leituras");
            git.LiberarTodos();
            await EsperarAsync(() => Grades(janela, "GradeCommits").All(g => g.Items.Count > 0));
            var grades = Grades(janela, "GradeCommits");
            grades.All(g => g.LayoutDasColunas is not null).Should().BeTrue();
            grades.Select(g => g.TranslatePoint(new Point(), janela).X).Should().BeInAscendingOrder();
        });
    }

    [Fact]
    public void Abas_montam_so_o_painel_escolhido_e_ja_no_proximo_layout()
    {
        ComJanelaDeCincoPaineis(ladoALado: false, async (janela, _) =>
        {
            var modelo = janela.Modelo;
            await EsperarAsync(() => Grades(janela, "GradeArquivos").Any(g => g.ActualHeight > 0));
            Montados(janela).SequenceEqual([modelo.Paineis[2]]).Should().BeTrue();

            modelo.PainelAtual = modelo.Paineis[4];
            janela.UpdateLayout();
            Montados(janela).SequenceEqual([modelo.Paineis[4]]).Should().BeTrue();

            modelo.LadoALado = true;
            await EsperarAsync(() => Montados(janela).Length == modelo.Paineis.Count);
        });
    }

    [Fact]
    public void Fechar_durante_a_montagem_nao_monta_mais_paineis_e_cancela_as_leituras()
    {
        ComJanelaDeCincoPaineis(ladoALado: true, async (janela, git) =>
        {
            var fechada = new TaskCompletionSource();
            janela.Closed += (_, _) => fechada.SetResult();
            Grades(janela, "GradeCommits").Length.Should().Be(1);
            janela.Close();
            await fechada.Task.WaitAsync(PrazoDaCarga);
            await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

            Grades(janela, "GradeCommits").Length.Should().BeLessThanOrEqualTo(1);
            janela.Modelo.Paineis.All(p => p.Visao is null).Should().BeTrue();
            await EsperarAsync(() => git.Cancelados == git.Lidos);
            git.Lidos.Should().BeLessThanOrEqualTo(2);
        });
    }

    static GradePadrao[] Grades(JanelaCherryPick janela, string nome) =>
        [.. Visuais.Descendentes(janela).OfType<GradePadrao>().Where(g => g.Name == nome)];

    static int GradesMontadas(JanelaCherryPick janela) =>
        Visuais.Descendentes(janela).OfType<GradePadrao>().Count(g => g.IsVisible && g.ActualHeight > 0);

    static PainelDeHistorico[] Montados(JanelaCherryPick janela) =>
        [.. Grades(janela, "GradeCommits").Where(g => g.IsVisible).Select(g => (PainelDeHistorico)g.DataContext)];

    static async Task EsperarAsync(Func<bool> condicao)
    {
        using var prazo = new CancellationTokenSource(PrazoDaCarga);
        while (!condicao()) await Task.Delay(10, prazo.Token);
    }

    static void ComJanelaDeCincoPaineis(bool ladoALado, Func<JanelaCherryPick, GitComCargaControlada, Task> testar) =>
        ComCargaControlada(async (modelo, git, servicos) =>
        {
            modelo.LadoALado = ladoALado;
            modelo.PainelAtual = modelo.Paineis[2];
            var janela = ActivatorUtilities.CreateInstance<JanelaCherryPick>(servicos, modelo);
            (janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation, janela.Left) = (false, false, WindowStartupLocation.Manual, -3000);
            janela.Show();
            try { await testar(janela, git); }
            finally { janela.Close(); }
        });
}
