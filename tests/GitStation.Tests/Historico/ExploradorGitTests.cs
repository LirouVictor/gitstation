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
        var historico = (await git.HistoricoDoArquivoAsync(repo.Caminho, commit, caminho)).Valor.Should().ContainSingle().Which;
        historico.Assunto.Should().Be("Origem do arquivo");
        historico.Hash.Should().Be(commit);
        historico.Adicionadas.Should().Be(1);
        var blame = (await git.BlameAsync(repo.Caminho, commit, caminho)).Valor;
        Encoding.UTF8.GetString(blame.Conteudo).Should().Be("texto antigo\n");
        blame.Blocos.Should().ContainSingle().Which.Commit.Hash.Should().Be(commit);
        (await git.ResolverAsync(repo.Caminho, "--help")).EhOk.Should().BeFalse();
        repo.BranchAtual.Should().Be("main");
        File.ReadAllText(Path.Combine(repo.Caminho, caminho)).Should().Be("texto local");
    }

    [Fact]
    public async Task Busca_de_arquivo_lista_todos_os_arquivos_do_commit_com_o_caminho_inteiro()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("src/app/Pedido.java", "class Pedido {}\n", "Pedido");
        repo.Commitar("docs/ação [1].md", "# doc\n", "Doc");
        var commit = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("depois.txt", "novo\n", "Depois do commit explorado");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var arquivos = (await git.ListarArquivosAsync(repo.Caminho, commit)).Valor;

        arquivos.Select(a => a.Caminho).Should().Contain(["src/app/Pedido.java", "docs/ação [1].md"]).And.NotContain("depois.txt");
        arquivos.Should().OnlyContain(a => a.Arquivo);
        var pedido = arquivos.Single(a => a.Caminho == "src/app/Pedido.java");
        pedido.Nome.Should().Be("Pedido.java");
        Encoding.UTF8.GetString((await git.LerArquivoAsync(repo.Caminho, pedido)).Valor).Should().Be("class Pedido {}\n");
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
