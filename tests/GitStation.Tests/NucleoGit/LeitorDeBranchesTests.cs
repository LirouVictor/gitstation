namespace GitStation.Tests.NucleoGit;

public sealed class LeitorDeBranchesTests
{
    [Fact]
    public async Task Compara_apenas_commits_exclusivos_de_cada_branch()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "-b", "feature/ajuste");
        repo.Commitar("a", "a", "da tarefa");
        repo.Rodar("checkout", "main");
        repo.Commitar("b", "b", "da base");
        var lados = (await new LeitorDeBranches(GitDeTeste.Criar()).CompararAsync(repo.Caminho, "refs/heads/feature/ajuste", "refs/heads/main")).Valor;
        lados.Esquerda.Should().ContainSingle().Which.Resumo.Should().EndWith("da tarefa");
        lados.Direita.Should().ContainSingle().Which.Resumo.Should().EndWith("da base");
    }

    [Fact]
    public async Task Lista_as_branches_locais_com_a_atual_marcada_e_o_ultimo_commit()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "-b", "feature/VENDAS-1");
        repo.Commitar("a.txt", "a\n", "VENDAS-1 primeira parte");
        var leitor = new LeitorDeBranches(GitDeTeste.Criar());

        var branches = (await leitor.ListarAsync(repo.Caminho)).Valor;

        branches.Select(b => b.Nome).Should().Contain(["main", "feature/VENDAS-1"]);
        var atual = branches.Single(b => b.Atual);
        atual.Nome.Should().Be("feature/VENDAS-1");
        atual.Assunto.Should().Be("VENDAS-1 primeira parte");
        atual.Commit.Should().NotBeEmpty();
        atual.Data.Should().NotBeNull();
        atual.Situacao.Should().Be("sem upstream");
        branches[0].Nome.Should().Be("feature/VENDAS-1", "a mais recente vem primeiro");
    }

    [Theory]
    [InlineData("", "", "sem upstream")]
    [InlineData("origin/main", "", "em dia")]
    [InlineData("origin/main", "ahead 2", "2 à frente")]
    [InlineData("origin/main", "ahead 1, behind 3", "1 à frente, 3 atrás")]
    [InlineData("origin/main", "gone", "upstream sumiu")]
    public void Traduz_a_relacao_com_o_upstream(string upstream, string trilha, string esperado) =>
        LeitorDeBranches.Situacao(upstream, trilha).Should().Be(esperado);
}
