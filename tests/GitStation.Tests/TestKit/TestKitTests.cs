using System.Net;

namespace GitStation.Tests.Kit;

public class TestKitTests
{
    [Fact]
    public void Repositorio_descartavel_tem_origin_local_branches_e_some_ao_descartar()
    {
        string raiz;
        using (var repo = RepositorioDescartavel.Criar())
        {
            raiz = repo.Raiz;
            repo.Raiz.Length.Should().BeLessThan(Path.GetTempPath().Length + 12, "caminho curto");
            repo.BranchAtual.Should().Be("main");
            repo.Rodar("remote", "get-url", "origin").Should().Be(repo.Origin);
            repo.Rodar("branch", "-r").Should().Contain("origin/develop").And.Contain("origin/feature/exemplo");
            repo.Rodar("status", "--porcelain").Should().BeEmpty();
            repo.Rodar("rev-list", "--count", "main..origin/main").Should().Be("0");
        }

        Directory.Exists(raiz).Should().BeFalse();
    }

    [Fact]
    public void Repositorios_de_testes_diferentes_nao_se_misturam()
    {
        using var a = RepositorioDescartavel.Criar();
        using var b = RepositorioDescartavel.Criar();

        a.Raiz.Should().NotBe(b.Raiz);
        a.Commitar("so-no-a.txt", "x", "so no a");
        b.Rodar("log", "--format=%s").Should().NotContain("so no a");
    }
}
