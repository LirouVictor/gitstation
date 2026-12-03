using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

public sealed class HistoricoDeLinhasTests
{
    [Fact]
    public async Task Rastreia_o_trecho_que_cresceu_e_ignora_o_metodo_vizinho()
    {
        using var repo = RepositorioDescartavel.Criar();
        const string arquivo = "dados/consulta ç.sql";
        var original = "inicio\nconsulta = 1\nfim\n\nseparador\n\nvizinho = 1\n";
        repo.Commitar(arquivo, original, "Cria os trechos");
        repo.Commitar(arquivo, original.Replace("vizinho = 1", "vizinho = 2", StringComparison.Ordinal), "Muda o vizinho");
        var antes = repo.Rodar("rev-parse", "HEAD").Trim();
        repo.Commitar(arquivo, "prefixo\ninicio\nconsulta = 1\nlinha nova\nfim\n\nseparador\n\nvizinho = 2\n", "Expande o trecho");
        repo.Commitar(arquivo, "prefixo\ninicio\nconsulta = 1\nfim\n\nseparador\n\nvizinho = 2\n", "Remove uma linha do trecho");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var atual = (await git.HistoricoDeLinhasAsync(repo.Caminho, "HEAD", arquivo, new(2, 4))).Valor;
        atual.Select(c => c.Commit.Assunto).Should().Equal("Remove uma linha do trecho", "Expande o trecho", "Cria os trechos");
        (atual[0].LinhaAnterior, atual[0].LinhaPosterior).Should().Be((4, null));
        (atual[1].LinhaAnterior, atual[1].LinhaPosterior).Should().Be((null, 4));
        atual[^1].Commit.Status.Should().Be('A');
        atual.Should().OnlyContain(c => c.Commit.Caminho == arquivo);

        var antigo = (await git.HistoricoDeLinhasAsync(repo.Caminho, antes, arquivo, new(1, 3))).Valor;
        antigo.Select(c => c.Commit.Assunto).Should().Equal("Cria os trechos");
        (await git.HistoricoDeLinhasAsync(repo.Caminho, "HEAD", arquivo, new(2, 4), limite: 1)).Valor.Should().ContainSingle();
        (await git.HistoricoDeLinhasAsync(repo.Caminho, "HEAD", arquivo, new(3, 2))).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Le_os_caminhos_antes_e_depois_do_renome_e_abre_o_diff_da_origem()
    {
        using var repo = RepositorioDescartavel.Criar();
        const string antes = "antes de mudar.txt", depois = "depois de mudar.txt";
        var texto = string.Join('\n', Enumerable.Range(1, 40).Select(i => $"linha original {i}")) + "\n";
        repo.Commitar(antes, texto, "Cria o arquivo");
        repo.Rodar("mv", antes, depois);
        repo.Commitar(depois, texto.Replace("linha original 12\n", "linha nova 12\n", StringComparison.Ordinal), "Renomeia e altera a seleção");
        var git = GitDeTeste.Criar();

        var historico = (await new ExploradorGit(git).HistoricoDeLinhasAsync(repo.Caminho, "HEAD", depois, new(12, 12))).Valor;
        historico.Select(c => c.Commit.Assunto).Should().Equal("Renomeia e altera a seleção", "Cria o arquivo");
        (historico[0].Commit.CaminhoAnterior, historico[0].Commit.Caminho, historico[0].Commit.Status).Should().Be((antes, depois, 'R'));
        (historico[0].LinhaAnterior, historico[0].LinhaPosterior).Should().Be((12, 12));
        historico[1].Commit.Caminho.Should().Be(antes);

        var modelo = (await new ServicoDiff(git).MontarRevisoesAsync(repo.Caminho, new(depois, TipoAlteracao.Renomeado, antes), new("HEAD"))).Valor;
        modelo.RevisaoDireita.Should().Be(historico[0].Commit.Hash);
        modelo.RevisaoEsquerda.Should().Be(historico[0].Commit.Hash + "^1");
        modelo.Esquerda!.Linhas[11].Should().Be("linha original 12");
    }
}
