using System.Text;
using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

public sealed class ExploradorGitTests
{
    [Fact]
    public async Task Explorar_tag_e_consultar_arquivo_preserva_checkout_e_alteracoes_locais()
    {
        using var repo = RepositorioDescartavel.Criar();
        const string caminho = "pasta/ação [1].txt";
        repo.Commitar(caminho, "texto antigo\n", "Origem do arquivo");
        repo.Rodar("tag", "versao-antiga");
        repo.Commitar(caminho, "texto novo\n", "Edicao recente");
        File.WriteAllText(Path.Combine(repo.Caminho, caminho), "texto local");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var commit = (await git.ResolverAsync(repo.Caminho, "versao-antiga")).Valor;
        var raiz = (await git.ListarAsync(repo.Caminho, commit, "")).Valor;
        var pasta = raiz.Single(e => e.Pasta && e.Nome == "pasta");
        var arquivo = (await git.ListarAsync(repo.Caminho, pasta.Objeto, "pasta/")).Valor.Should().ContainSingle().Which;
        arquivo.Caminho.Should().Be(caminho);
        Encoding.UTF8.GetString((await git.LerArquivoAsync(repo.Caminho, arquivo)).Valor).Should().Be("texto antigo\n");
        var historico = (await git.HistoricoAsync(repo.Caminho, commit, caminho)).Valor.Should().ContainSingle().Which;
        historico.Rotulo.Should().Contain("Origem do arquivo");
        historico.Hash.Should().Be(commit);
        var blame = (await git.BlameAsync(repo.Caminho, commit, caminho)).Valor.Should().ContainSingle().Which;
        blame.Rotulo.Should().Contain("texto antigo");
        blame.Hash.Should().Be(commit);
        (await git.ResolverAsync(repo.Caminho, "--help")).EhOk.Should().BeFalse();
        repo.BranchAtual.Should().Be("main");
        File.ReadAllText(Path.Combine(repo.Caminho, caminho)).Should().Be("texto local");
    }

    [Fact]
    public async Task Reflog_recupera_commit_em_nova_branch_sem_trocar_head()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("recuperar.txt", "observar\n", "Commit recuperavel");
        var perdido = repo.Rodar("rev-parse", "HEAD");
        repo.Rodar("reset", "--hard", "HEAD^");
        var atual = repo.Rodar("rev-parse", "HEAD");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var evento = (await git.ReflogAsync(repo.Caminho)).Valor.First(e => e.Hash == perdido);
        evento.Descricao.Should().Contain("Commit recuperavel");
        (await git.CriarBranchAsync(repo.Caminho, "recuperada", evento.Hash)).EhOk.Should().BeTrue();
        (await git.CriarBranchAsync(repo.Caminho, "recuperada", atual)).EhOk.Should().BeFalse();
        repo.Rodar("rev-parse", "recuperada").Should().Be(perdido);
        repo.Rodar("rev-parse", "HEAD").Should().Be(atual);
    }
}
