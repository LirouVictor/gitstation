using Menage.Core.CherryPick;
using Menage.Core.Historico;
using Menage.Tests.NucleoGit;

namespace Menage.Tests.JanelaPrincipal;

public sealed class DetalhesDoCommitTests : NucleoGitBase
{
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
