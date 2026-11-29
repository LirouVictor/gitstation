using System.Windows;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.TestKit;

namespace GitStation.App.Tests;

/// <summary>
/// "Comparar dois commits" do histórico: só com dois selecionados, o mais antigo como "antes", e a janela lista todos os
/// arquivos que mudaram entre eles (não só os do commit de cima).
/// </summary>
public sealed class CompararDoisCommitsTests
{
    static LinhaDeCommit Linha(int indice) =>
        new(new CommitLinha(new string((char)('a' + indice), 40), "Autor", "autor@exemplo.com", $"Commit {indice}", "", DateTime.Now), indice, false);

    [Fact]
    public void So_compara_com_exatamente_dois_e_o_mais_antigo_e_o_antes()
    {
        var (novo, meio, velho) = (Linha(0), Linha(3), Linha(7));
        PainelDeHistorico.ParaComparar([velho, novo]).Should().Be((velho, novo));
        PainelDeHistorico.ParaComparar([novo]).Should().BeNull();
        PainelDeHistorico.ParaComparar([novo, meio, velho]).Should().BeNull();
    }

    [Fact]
    public void Resumo_diz_que_sao_todos_os_arquivos_entre_os_dois_commits()
    {
        var revisoes = new RevisoesDoDiff(new string('b', 40), new string('a', 40));
        JanelaDiff.ResumoDaComparacao(revisoes, 3).Should().StartWith("3 arquivos mudaram de aaaaaaaaa até bbbbbbbbb");
        JanelaDiff.ResumoDaComparacao(revisoes, 1).Should().StartWith("1 arquivo mudou");
        JanelaDiff.ResumoDaComparacao(new RevisoesDoDiff("bbb"), 3).Should().BeNull("diff de um commit só não é comparação");
        JanelaDiff.ResumoDaComparacao(new RevisoesDoDiff("bbb", "aaa", Stash: true), 3).Should().BeNull();
    }

    [Fact]
    public void Janela_lista_os_arquivos_de_todos_os_commits_entre_os_dois()
    {
        using var repo = RepositorioDescartavel.Criar();
        var inicio = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("pasta/b.txt", "b\n", "Segundo");
        repo.Commitar("c.txt", "c\n", "Terceiro");
        var fim = repo.Rodar("rev-parse", "HEAD");

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).CriarRevisoes(repo.Caminho, new RevisoesDoDiff(fim, inicio));
            await janela.RecarregarAsync();
            janela.ListaDeArquivos.Total.Should().Be(3);
            janela.Title.Should().StartWith("Comparação entre dois commits");
            janela.ResumoDasRevisoes.Visibility.Should().Be(Visibility.Visible);
            janela.ResumoDasRevisoes.Text.Should().StartWith("3 arquivos mudaram");
            janela.Close();
            // A lista escolhe o primeiro arquivo e o diff dele ainda lê o git em segundo plano: espera antes de apagar o repositório.
            await Task.Delay(1000);
        });
    }

    [Fact]
    public void Botao_so_habilita_com_dois_selecionados()
    {
        var painel = new PainelDeHistorico(new("p", "c:/p", []), null!, null!, somenteConsulta: true);
        var avisos = new List<string?>();
        painel.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);
        painel.QuantidadeSelecionada = 1;
        painel.PodeComparar.Should().BeFalse();
        painel.QuantidadeSelecionada = 2;
        painel.PodeComparar.Should().BeTrue();
        avisos.Should().Contain(nameof(PainelDeHistorico.PodeComparar));
        painel.QuantidadeSelecionada = 3;
        painel.PodeComparar.Should().BeFalse();
    }
}
