using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Protecao;
using GitStation.Core.Operacoes.Remotos;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class EdicaoGitTests : NucleoGitBase
{
    AmendEmProjeto Amend() => new(Projetos, Dialogos, Progresso, GitExec, Consultas, new EnvioParaOrigin(GitExec, RegrasDeProtecao.Padrao));

    async Task<PreviaDeAmend> PrepararAsync() => (await Amend().PrepararAsync(Projeto)).Valor;

    [Fact]
    public async Task Amend_sem_marcados_preserva_o_indice_e_altera_so_a_mensagem()
    {
        Repo.Commitar("a.txt", "original", "antiga");
        Escrever("a.txt", "staging");
        Repo.Rodar("add", "a.txt");
        var opcoes = new OpcoesDeAmend(await PrepararAsync(), "corrigida")
        {
            Selecao = new Dictionary<string, IReadOnlyList<GitStation.Core.Diff.ArquivoAlterado>> { [Projeto.Caminho] = [] },
        };
        Unico(await Amend().ExecutarAsync(opcoes)).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("show", "HEAD:a.txt").Should().Be("original");
        Repo.Rodar("show", ":a.txt").Should().Be("staging");
        Repo.Rodar("log", "-1", "--format=%s").Should().Be("corrigida");
    }

    [Fact]
    public async Task Amend_padrao_leva_os_versionados_da_pasta_sem_passar_pela_staging()
    {
        Repo.Commitar("a.txt", "antes\n", "Mensagem antiga");
        var pai = Repo.Rodar("rev-parse", "HEAD^");
        Escrever("a.txt", "mudança só na pasta\n");
        Escrever("novo.txt", "novo\n");
        var previa = await PrepararAsync();
        previa.Mensagem.Should().Be("Mensagem antiga");
        previa.Publicado.Should().BeFalse();

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(previa, "Mensagem corrigida")));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Mensagem.Should().StartWith("Último commit corrigido: " + item.Dados!.Hash);
        Repo.Rodar("log", "-1", "--format=%s").Should().Be("Mensagem corrigida");
        Repo.Rodar("rev-parse", "HEAD^").Should().Be(pai);
        Repo.Rodar("show", "HEAD:a.txt").Should().Be("mudança só na pasta");
        Repo.Rodar("status", "--porcelain").Should().Be("?? novo.txt");
    }

    [Fact]
    public async Task Amend_incluindo_novos_leva_tambem_os_arquivos_novos()
    {
        Repo.Commitar("a.txt", "antes\n", "Mensagem antiga");
        Escrever("novo.txt", "novo\n");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(await PrepararAsync(), "Mensagem antiga", IncluirNovos: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("show", "HEAD:novo.txt").Should().Be("novo");
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
    }

    [Fact]
    public async Task Amend_somente_staging_preserva_o_que_esta_so_na_pasta()
    {
        Repo.Commitar("publicado.txt", "antes\n", "Mensagem antiga");
        Escrever("preparado.txt", "staging\n");
        Repo.Rodar("add", "preparado.txt");
        Escrever("publicado.txt", "mudança fora da staging\n");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(await PrepararAsync(), "Mensagem corrigida", SomenteStaging: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("show", "HEAD:preparado.txt").Should().Be("staging");
        Repo.Rodar("show", "HEAD:publicado.txt").Should().Be("antes");
        Repo.Rodar("status", "--porcelain").Should().Be(" M publicado.txt");
    }

    [Fact]
    public async Task Amend_sem_arquivos_no_escopo_corrige_so_a_mensagem()
    {
        Repo.Commitar("a.txt", "antes\n", "Mensagem antiga");
        var arvore = Repo.Rodar("rev-parse", "HEAD^{tree}");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(await PrepararAsync(), "Mensagem corrigida\n\ncorpo")));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Mensagem.Should().Contain("só a mensagem");
        Repo.Rodar("log", "-1", "--format=%B").Should().Be("Mensagem corrigida\n\ncorpo");
        Repo.Rodar("rev-parse", "HEAD^{tree}").Should().Be(arvore);
    }

    [Fact]
    public async Task Amend_recusa_quando_o_HEAD_mudou_depois_da_previa()
    {
        var previa = await PrepararAsync();
        Repo.Commitar("outro.txt", "x\n", "Commit feito por fora");
        var head = Repo.Rodar("rev-parse", "HEAD");
        Escrever("outro.txt", "y\n");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(previa, "Nova mensagem")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("Abra o amend novamente");
        Repo.Rodar("rev-parse", "HEAD").Should().Be(head);
        Repo.Rodar("status", "--porcelain").Should().Be(" M outro.txt");
    }

    [Fact]
    public async Task Amend_de_commit_ja_publicado_nao_faz_push()
    {
        Repo.Commitar("publicado.txt", "antes\n", "Mensagem antiga");
        Repo.Rodar("push", "origin", "main");
        var noRemoto = Repo.Rodar("rev-parse", "origin/main");
        var previa = await PrepararAsync();
        previa.Remotas.Should().Contain("origin/main");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(previa, "Mensagem corrigida", Push: true)));

        item.Situacao.Should().Be(Situacao.Aviso, item.Mensagem);
        item.Mensagem.Should().Contain("force-with-lease");
        item.Dados!.Enviado.Should().BeFalse();
        Repo.Rodar("log", "-1", "--format=%s").Should().Be("Mensagem corrigida");
        Repo.Rodar("ls-remote", "origin", "refs/heads/main").Should().StartWith(noRemoto);
    }

    [Fact]
    public async Task Amend_local_com_push_publica_o_commit_corrigido()
    {
        Repo.Rodar("switch", "-c", "feat/amend");
        Repo.Commitar("a.txt", "antes\n", "feat: antes");

        var item = Unico(await Amend().ExecutarAsync(new OpcoesDeAmend(await PrepararAsync(), "feat: depois", Push: true, PublicarNova: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Enviado.Should().BeTrue();
        Repo.Rodar("ls-remote", "origin", "refs/heads/feat/amend").Should().StartWith(Repo.Rodar("rev-parse", "HEAD"));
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
