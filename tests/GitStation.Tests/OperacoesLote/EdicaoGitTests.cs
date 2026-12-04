using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Remotos;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class EdicaoGitTests : NucleoGitBase
{
    [Fact]
    public async Task Amend_identifica_commit_publicado_e_inclui_so_a_staging()
    {
        Repo.Commitar("publicado.txt", "antes\n", "Mensagem antiga");
        Repo.Rodar("push", "origin", "main");
        var anterior = Repo.Rodar("rev-parse", "HEAD");
        var pai = Repo.Rodar("rev-parse", "HEAD^");
        File.WriteAllText(Arquivo("preparado.txt"), "staging\n");
        Repo.Rodar("add", "preparado.txt");
        File.WriteAllText(Arquivo("publicado.txt"), "mudança fora da staging\n");
        var amend = new AmendEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);
        var previa = (await amend.PrepararAsync(Projeto)).Valor;
        previa.Remotas.Should().Contain("origin/main");
        previa.Mensagem.Should().Be("Mensagem antiga");

        var item = Unico(await amend.ExecutarAsync(new OpcoesDeAmend(previa, "Mensagem corrigida")));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("log", "-1", "--format=%s").Should().Be("Mensagem corrigida");
        Repo.Rodar("rev-parse", "HEAD^").Should().Be(pai);
        Repo.Rodar("rev-parse", "origin/main").Should().Be(anterior);
        Repo.Rodar("show", "HEAD:preparado.txt").Should().Be("staging");
        Repo.Rodar("show", "HEAD:publicado.txt").Should().Be("antes");
    }

    [Fact]
    public async Task Amend_recusa_indice_alterado_depois_da_previa()
    {
        var amend = new AmendEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);
        var previa = (await amend.PrepararAsync(Projeto)).Valor;
        File.WriteAllText(Arquivo("preparado.txt"), "mudança\n");
        Repo.Rodar("add", "preparado.txt");

        var item = Unico(await amend.ExecutarAsync(new OpcoesDeAmend(previa, "Nova mensagem")));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(previa.Head);
        Repo.Rodar("diff", "--cached", "--name-only").Should().Be("preparado.txt");
    }

    [Fact]
    public async Task Remotos_adiciona_renomeia_e_altera_url_sem_perder_enderecos_adicionais()
    {
        var op = new GerenciarRemotosEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);
        var url = "https://example.test/original.git";
        Unico(await op.ExecutarAsync(new PlanoDeRemoto(Projeto, AcaoDeRemoto.Adicionar, "espelho", url))).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("remote", "set-url", "--add", "espelho", "https://example.test/secundario.git");
        Repo.Rodar("remote", "set-url", "--push", "espelho", "https://example.test/push.git");
        var espelho = (await op.ListarAsync(Projeto)).Valor.Single(r => r.Nome == "espelho");
        var renomear = Unico(await op.ExecutarAsync(new PlanoDeRemoto(Projeto, AcaoDeRemoto.Renomear, "espelho", "backup", espelho)));
        renomear.Situacao.Should().Be(Situacao.Ok, renomear.Mensagem);
        var backup = (await op.ListarAsync(Projeto)).Valor.Single(r => r.Nome == "backup");
        var editar = Unico(await op.ExecutarAsync(new PlanoDeRemoto(Projeto, AcaoDeRemoto.AlterarUrl, "backup", "https://example.test/novo.git", backup)));
        editar.Situacao.Should().Be(Situacao.Ok, editar.Mensagem);
        Repo.Rodar("remote", "get-url", "--all", "backup").Split('\n').Should()
            .Equal("https://example.test/novo.git", "https://example.test/secundario.git");
        Repo.Rodar("remote", "get-url", "--push", "backup").Should().Be("https://example.test/push.git");
        var repetida = Unico(await op.ExecutarAsync(new PlanoDeRemoto(Projeto, AcaoDeRemoto.AlterarUrl, "backup", url, backup)));
        repetida.Situacao.Should().Be(Situacao.Erro);
    }
}
