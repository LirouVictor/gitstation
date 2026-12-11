using GitStation.Core.Processos;
using GitStation.Core.Repos;

namespace GitStation.Tests.NucleoGit;

public sealed class LeitorDePullRequestTests
{
    [Theory]
    [InlineData("git@github.com:empresa/projeto.git", "empresa/projeto")]
    [InlineData("ssh://git@github.com/empresa/projeto.git", "empresa/projeto")]
    [InlineData("https://github.com/empresa/projeto.git", "empresa/projeto")]
    [InlineData("https://github.com.exemplo.org/empresa/projeto.git", null)]
    [InlineData("https://gitlab.com/empresa/projeto.git", null)]
    public void Reconhece_somente_remotos_do_GitHub(string url, string? repositorio) =>
        LeitorDePullRequest.RepositorioGithub(url).Should().Be(repositorio);

    [Theory]
    [InlineData("{\"conclusion\":\"SUCCESS\"},{\"state\":\"SUCCESS\"}", ChecksDoPullRequest.Aprovados)]
    [InlineData("{\"conclusion\":\"\"},{\"state\":\"PENDING\"}", ChecksDoPullRequest.Pendentes)]
    [InlineData("{\"state\":\"PENDING\"},{\"conclusion\":\"FAILURE\"}", ChecksDoPullRequest.Falharam)]
    [InlineData("", ChecksDoPullRequest.SemChecks)]
    public void Le_checks_e_revisao_do_pr_da_branch(string checks, ChecksDoPullRequest esperado)
    {
        var json = $$"""
            [{"number":8,"url":"https://github.com/empresa/projeto/pull/8","isCrossRepository":true},
             {"number":9,"url":"https://example.org/empresa/projeto/pull/9"},
             {"number":10,"url":"https://github.com/empresa/projeto/pull/10","isDraft":true,"reviewDecision":"REVIEW_REQUIRED","statusCheckRollup":[{{checks}}]}]
            """;
        var resultado = LeitorDePullRequest.Interpretar(json, "empresa/projeto");
        resultado.Should().Be(new PullRequest(10, new("https://github.com/empresa/projeto/pull/10"), true, esperado, "REVIEW_REQUIRED"));
    }

    [Fact]
    public async Task Usa_a_branch_remota_rastreada_e_nao_consulta_remoto_local()
    {
        using var repo = RepositorioDescartavel.Criar();
        var runner = new RunnerFalso(_ => RunnerFalso.Saida(0, "[]"));
        var leitor = new LeitorDePullRequest(GitDeTeste.Criar(), runner);
        (await leitor.LerAsync(repo.Caminho, "main", default)).Should().Be(new ConsultaDePullRequest());
        runner.Comandos.Should().BeEmpty();

        repo.Rodar("remote", "set-url", "origin", "git@github.com:empresa/projeto.git");
        repo.Rodar("branch", "-m", "main", "local");
        (await leitor.LerAsync(repo.Caminho, "local", default)).Should().Be(new ConsultaDePullRequest());
        var comando = runner.Comandos.Should().ContainSingle().Subject;
        comando.Arquivo.Should().Be("gh.exe");
        comando.Argumentos.Should().Contain("--head=main").And.Contain("github.com/empresa/projeto");
        var semGh = new LeitorDePullRequest(GitDeTeste.Criar(), new RunnerFalso(_ => SaidaProcesso.NaoIniciou("gh ausente")));
        (await semGh.LerAsync(repo.Caminho, "local", default)).Indisponivel.Should().BeTrue();
    }
}
