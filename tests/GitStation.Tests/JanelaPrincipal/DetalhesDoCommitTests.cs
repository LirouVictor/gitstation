using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Diff;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.JanelaPrincipal;

public sealed class DetalhesDoCommitTests : NucleoGitBase
{
    [Fact]
    public async Task Arquivo_de_merge_abre_diff_em_relacao_ao_primeiro_pai()
    {
        Repo.Rodar("checkout", "-b", "feature/diff");
        Repo.Commitar("README.md", "mudou na feature\n", "Mudança");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("main.txt", "outro arquivo\n", "Avanço na main");
        Repo.Rodar("merge", "--no-ff", "feature/diff", "-m", "Merge de teste");
        var hash = Repo.Rodar("rev-parse", "HEAD");
        var detalhes = await new LeitorDeDetalhes(GitExec).LerAsync(Repo.Caminho, hash);
        var revisoes = new RevisoesDoDiff(hash);
        var diff = new ServicoDiff(GitExec);

        var arquivo = (await diff.ListarRevisoesAsync(Repo.Caminho, revisoes)).Valor.Should().ContainSingle().Which;
        arquivo.Caminho.Should().Be(detalhes.Arquivos.Should().ContainSingle().Which.Caminho).And.Be("README.md");
        var conteudo = (await diff.MontarRevisoesAsync(Repo.Caminho, arquivo, revisoes)).Valor;
        conteudo.Esquerda!.Linhas.Should().Contain("exemplo");
        conteudo.Direita!.Linhas.Should().Contain("mudou na feature");
    }

    [Fact]
    public async Task Branches_do_commit_incluem_locais_e_remotas_sem_o_atalho_de_head()
    {
        var hash = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("remote", "set-head", "origin", "main");
        var leitor = new LeitorDeHistorico(GitExec);

        var resultado = await leitor.ConsultarBranchesDoCommitAsync(Repo.Caminho, hash);

        resultado.Valor.Should().Contain(["main", "origin/main", "feature/exemplo"])
            .And.NotContain(["origin", "origin/HEAD"]);
        (await leitor.ConsultarBranchesDoCommitAsync(Repo.Caminho, "0000000000000000000000000000000000000000")).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Arquivos_tem_status_e_estatisticas_do_commit()
    {
        Repo.Commitar("arquivo antigo.txt", "anterior\n", "arquivo anterior");
        File.Delete(Arquivo("arquivo antigo.txt"));
        Escrever("arquivo novo.txt", "linha 1\nlinha 2\n");
        Repo.Rodar("add", "-A");
        Repo.Rodar("commit", "-m", "substitui arquivo");
        var hash = Repo.Rodar("rev-parse", "HEAD");

        var detalhes = await new LeitorDeDetalhes(GitExec).LerAsync(Repo.Caminho, hash);

        detalhes.Mensagem.Should().Be("substitui arquivo");
        detalhes.Arquivos.Should().BeEquivalentTo([
            new ArquivoDoCommit("arquivo antigo.txt", "Excluído", "0", "1"),
            new ArquivoDoCommit("arquivo novo.txt", "Adicionado", "2", "0"),
        ]);
    }
}
