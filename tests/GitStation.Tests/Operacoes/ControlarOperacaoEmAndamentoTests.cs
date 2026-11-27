using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Projetos;

namespace GitStation.Tests.Operacoes;

public sealed class ControlarOperacaoEmAndamentoTests
{
    static (RepositorioDescartavel Repo, GitExecutor Git, ConsultasGit Consultas) ConflitoEntreBranches()
    {
        var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "-b", "trabalho");
        repo.Commitar("README.md", "mudanca local\n", "Alteracao da branch");
        repo.Rodar("checkout", "main");
        repo.Commitar("README.md", "base concorrente\n", "Alteracao da base");
        repo.Rodar("checkout", "trabalho");
        var git = GitDeTeste.Criar();
        return (repo, git, new ConsultasGit(git));
    }

    static ControlarOperacaoEmAndamento Operacao(GitExecutor git, ConsultasGit consultas, DialogosFalsos dialogos) =>
        new(new ProjetosEmMemoria([]), dialogos, new ProgressoNulo(), git, consultas);

    [Theory]
    [InlineData(PassoDaOperacao.Continuar, "resolvido", false)]
    [InlineData(PassoDaOperacao.Pular, "base concorrente", true)]
    [InlineData(PassoDaOperacao.Abortar, "mudanca local", true)]
    public async Task Controla_rebase_interrompido_por_conflito(PassoDaOperacao passo, string esperado, bool confirma)
    {
        var (repo, git, consultas) = ConflitoEntreBranches();
        using var _ = repo;
        (await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("rebase").Argumento("main"))).EhOk.Should().BeFalse();
        (await consultas.RebaseEmAndamentoAsync(repo.Caminho)).Should().BeTrue();

        if (passo == PassoDaOperacao.Continuar)
        {
            File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "resolvido\n");
            repo.Rodar("add", "README.md");
        }
        var dialogos = new DialogosFalsos();
        var resultado = await Operacao(git, consultas, dialogos).ExecutarAsync(new(repo.ComoProjeto(), passo));

        resultado.Valor.Itens.Should().ContainSingle().Which.Resultado.Situacao.Should().Be(Situacao.Ok);
        dialogos.Previas.Should().HaveCount(confirma ? 1 : 0);
        (await consultas.RebaseEmAndamentoAsync(repo.Caminho)).Should().BeFalse();
        repo.BranchAtual.Should().Be("trabalho");
        File.ReadAllText(Path.Combine(repo.Caminho, "README.md")).Trim().Should().Be(esperado);
    }

    [Fact]
    public async Task Abortar_merge_em_conflito_volta_a_branch_ao_estado_anterior()
    {
        var (repo, git, consultas) = ConflitoEntreBranches();
        using var _ = repo;
        var antes = repo.Rodar("rev-parse", "HEAD");
        (await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("merge").Argumento("main"))).EhOk.Should().BeFalse();
        (await consultas.OperacaoEmAndamentoAsync(repo.Caminho)).Should().Be("merge em andamento");

        var dialogos = new DialogosFalsos();
        var resultado = await Operacao(git, consultas, dialogos).ExecutarAsync(new(repo.ComoProjeto(), PassoDaOperacao.Abortar));

        resultado.Valor.Itens.Should().ContainSingle().Which.Resultado.Mensagem.Should().Be("Merge abortado.");
        dialogos.Previas.Should().ContainSingle().Which.Titulo.Should().Be("Abortar merge");
        (await consultas.OperacaoEmAndamentoAsync(repo.Caminho)).Should().BeEmpty();
        repo.Rodar("rev-parse", "HEAD").Should().Be(antes);
    }

    [Fact]
    public async Task Concluir_merge_resolvido_faz_o_commit_e_merge_nao_aceita_pular()
    {
        var (repo, git, consultas) = ConflitoEntreBranches();
        using var _ = repo;
        (await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("merge").Argumento("main"))).EhOk.Should().BeFalse();
        var operacao = Operacao(git, consultas, new DialogosFalsos());

        var pular = await operacao.ExecutarAsync(new(repo.ComoProjeto(), PassoDaOperacao.Pular));
        pular.Valor.Itens.Should().ContainSingle().Which.Resultado.Situacao.Should().Be(Situacao.Erro);

        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "resolvido\n");
        repo.Rodar("add", "README.md");
        var concluir = await operacao.ExecutarAsync(new(repo.ComoProjeto(), PassoDaOperacao.Continuar));

        concluir.Valor.Itens.Should().ContainSingle().Which.Resultado.Situacao.Should().Be(Situacao.Ok);
        (await consultas.OperacaoEmAndamentoAsync(repo.Caminho)).Should().BeEmpty();
        repo.Rodar("log", "-1", "--format=%P").Split(' ').Should().HaveCount(2, "é um commit de merge");
    }

    [Fact]
    public async Task Abortar_cherry_pick_em_conflito()
    {
        var (repo, git, consultas) = ConflitoEntreBranches();
        using var _ = repo;
        (await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("cherry-pick").Argumento("main"))).EhOk.Should().BeFalse();
        (await consultas.OperacaoEmAndamentoAsync(repo.Caminho)).Should().Be("cherry-pick em andamento");

        var resultado = await Operacao(git, consultas, new DialogosFalsos()).ExecutarAsync(new(repo.ComoProjeto(), PassoDaOperacao.Abortar));

        resultado.Valor.Itens.Should().ContainSingle().Which.Resultado.Situacao.Should().Be(Situacao.Ok);
        (await consultas.OperacaoEmAndamentoAsync(repo.Caminho)).Should().BeEmpty();
        File.ReadAllText(Path.Combine(repo.Caminho, "README.md")).Trim().Should().Be("mudanca local");
    }
}
