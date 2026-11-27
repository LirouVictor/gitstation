using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Rebase;
using GitStation.Core.Projetos;

namespace GitStation.Tests.Operacoes;

public sealed class ControlarRebaseTests
{
    [Theory]
    [InlineData(PassoDeRebase.Continuar, "resolvido", false)]
    [InlineData(PassoDeRebase.Pular, "base concorrente", true)]
    [InlineData(PassoDeRebase.Abortar, "mudanca local", true)]
    public async Task Controla_rebase_interrompido_por_conflito(PassoDeRebase passo, string esperado, bool confirma)
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "-b", "trabalho");
        repo.Commitar("README.md", "mudanca local\n", "Alteracao da branch");
        repo.Rodar("checkout", "main");
        repo.Commitar("README.md", "base concorrente\n", "Alteracao da base");
        repo.Rodar("checkout", "trabalho");
        var git = GitDeTeste.Criar();
        (await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("rebase").Argumento("main"))).EhOk.Should().BeFalse();
        var consultas = new ConsultasGit(git);
        (await consultas.RebaseEmAndamentoAsync(repo.Caminho)).Should().BeTrue();

        if (passo == PassoDeRebase.Continuar)
        {
            File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "resolvido\n");
            repo.Rodar("add", "README.md");
        }
        var dialogos = new DialogosFalsos();
        var operacao = new ControlarRebase(new ProjetosEmMemoria([]), dialogos, new ProgressoNulo(), git, consultas);
        var resultado = await operacao.ExecutarAsync(new(repo.ComoProjeto(), passo));

        resultado.Valor.Itens.Should().ContainSingle().Which.Resultado.Situacao.Should().Be(Situacao.Ok);
        dialogos.Previas.Should().HaveCount(confirma ? 1 : 0);
        (await consultas.RebaseEmAndamentoAsync(repo.Caminho)).Should().BeFalse();
        repo.BranchAtual.Should().Be("trabalho");
        File.ReadAllText(Path.Combine(repo.Caminho, "README.md")).Trim().Should().Be(esperado);
    }
}
