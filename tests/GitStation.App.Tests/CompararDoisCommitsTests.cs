using System.Windows;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.TestKit;

namespace GitStation.App.Tests;

/// <summary>
/// Os dois modos de comparação do histórico usam os commits selecionados e deixam o modo explícito no diff.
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
    public void Comparacao_de_estados_usa_os_commits_selecionados()
    {
        var (novo, velho) = (Linha(0), Linha(7));
        PainelDeHistorico.RevisoesParaComparar([novo, velho]).Should()
            .Be(new RevisoesDoDiff(novo.Commit.Hash, velho.Commit.Hash));
        PainelDeHistorico.RevisoesParaComparar([novo]).Should().BeNull();
    }

    [Fact]
    public void Resumo_distingue_estados_e_saldo_do_intervalo()
    {
        var revisoes = new RevisoesDoDiff(new string('b', 40), new string('a', 40), IncluirAntes: true);
        JanelaDiff.ResumoDaComparacao(revisoes, 3).Should()
            .Be("Saldo das mudanças de antes de aaaaaaaaa até bbbbbbbbb. 3 arquivos diferentes.");
        JanelaDiff.ResumoDaComparacao(revisoes with { IncluirAntes = false }, 1).Should()
            .Be("Estados em aaaaaaaaa e bbbbbbbbb. 1 arquivo diferente.");
        JanelaDiff.ResumoDaComparacao(new RevisoesDoDiff("bbb"), 3).Should().BeNull("diff de um commit só não é comparação");
        JanelaDiff.ResumoDaComparacao(new RevisoesDoDiff("bbb", "aaa", Stash: true), 3).Should().BeNull();
    }

    [Fact]
    public void Janela_lista_os_arquivos_de_dois_commits_consecutivos_que_mexem_em_arquivos_diferentes()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("PedidoService.java", "pedido\n", "Mais antigo");
        var antigo = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("ProdutoUnidadeService.java", "produto\n", "Filho");
        repo.Commitar("ProdutoUnidadeServiceTest.java", "teste\n", "Filho, teste");
        repo.Rodar("reset", "--soft", "HEAD~1");
        repo.Rodar("commit", "--amend", "-m", "Filho direto, dois arquivos");
        var novo = repo.Rodar("rev-parse", "HEAD");
        var linhas = new[] { new LinhaDeCommit(new CommitLinha(novo, "A", "a@exemplo.com", "Filho", "", DateTime.Now), 0, false),
            new LinhaDeCommit(new CommitLinha(antigo, "A", "a@exemplo.com", "Mais antigo", "", DateTime.Now), 1, false) };

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var servico = new ServicoDiff(GitDeTeste.Criar());
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), null!, null!, somenteConsulta: true);
            await painel.AtualizarComparacoesAsync(servico, linhas);
            painel.PodeCompararIntervalo.Should().BeTrue();
            var janela = new JanelaDiff.Fabrica(servico).CriarRevisoes(repo.Caminho, painel.IntervaloValidado!);
            await janela.RecarregarAsync();
            janela.ListaDeArquivos.Total.Should().Be(3, "o arquivo do commit mais antigo também entra");
            janela.Title.Should().StartWith("Intervalo inclusivo de commits");
            janela.ResumoDasRevisoes.Visibility.Should().Be(Visibility.Visible);
            janela.ResumoDasRevisoes.Text.Should().Be($"Saldo das mudanças de antes de {antigo[..9]} até {novo[..9]}. 3 arquivos diferentes.");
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
