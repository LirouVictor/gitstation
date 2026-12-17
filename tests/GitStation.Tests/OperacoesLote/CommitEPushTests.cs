using GitStation.Core.Estado;
using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Protecao;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class CommitEPushTests : NucleoGitBase
{
    CommitEmLote Commit() => new(Projetos, Dialogos, Progresso, GitExec, new LeitorDeEstado(GitExec), Envio(RegrasDeProtecao.Padrao));

    PushEmLote Push(IRegrasDeProtecao? regras = null) =>
        new(Projetos, Dialogos, Progresso, new LeitorDeEstado(GitExec), regras ?? RegrasDeProtecao.Padrao, Envio(regras ?? RegrasDeProtecao.Padrao));

    EnvioParaOrigin Envio(IRegrasDeProtecao regras) => new(GitExec, regras);

    string UltimaMensagem => Repo.Rodar("log", "-1", "--format=%B");

    [Fact]
    public async Task Selecao_de_renomeado_leva_os_dois_caminhos_sem_incluir_novos_desmarcados()
    {
        Repo.Rodar("mv", "README.md", "novo [1].md");
        Escrever("fora.txt", "fora");
        var commit = Commit();
        var previa = (await commit.ListarAsync([Projeto])).Single();
        var opcoes = new OpcoesDeCommit("renomear", IncluirNovos: true)
        {
            Selecao = new Dictionary<string, IReadOnlyList<GitStation.Core.Diff.ArquivoAlterado>>
            {
                [Projeto.Caminho] = [previa.Arquivos.Single(a => a.Caminho == "novo [1].md")],
            },
        };
        Unico(await commit.ExecutarAsync(opcoes)).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("status", "--porcelain").Should().Be("?? fora.txt");
        Repo.Rodar("ls-tree", "--name-only", "HEAD").Should().Be("novo [1].md");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Selecao_preserva_staging_dos_desmarcados(bool staging)
    {
        Escrever("README.md", "indice");
        Escrever("fora.txt", "fora");
        Repo.Rodar("add", ".");
        Escrever("README.md", "pasta");
        var commit = Commit();
        var previa = (await commit.ListarAsync([Projeto])).Single();
        var opcoes = new OpcoesDeCommit("parcial", SomenteStaging: staging)
        {
            Selecao = new Dictionary<string, IReadOnlyList<GitStation.Core.Diff.ArquivoAlterado>>
            {
                [Projeto.Caminho] = [previa.Arquivos.Single(a => a.Caminho == "README.md")],
            },
        };
        Unico(await commit.ExecutarAsync(opcoes)).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("show", "HEAD:README.md").Should().Be(staging ? "indice" : "pasta");
        Repo.Rodar("diff", "--cached", "--name-only").Should().Be("fora.txt");
        Repo.Rodar("diff", "--name-only").Should().Be(staging ? "README.md" : "");
    }

    [Fact]
    public async Task Commit_so_leva_versionados_por_padrao_e_novos_com_a_opcao()
    {
        Repo.Rodar("checkout", "-b", "feat");
        Escrever("README.md", "alterado\n");
        Escrever("novo.txt", "novo\n");

        var item = Unico(await Commit().ExecutarAsync(new OpcoesDeCommit("feat: mexe no readme\n\ncorpo")));

        item.Situacao.Should().Be(Situacao.Ok);
        UltimaMensagem.Should().Contain("corpo");
        Repo.Rodar("status", "--porcelain").Should().Be("?? novo.txt");

        var segundo = Unico(await Commit().ExecutarAsync(new OpcoesDeCommit("feat: novo", IncluirNovos: true)));
        segundo.Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
    }

    [Fact]
    public async Task Commit_somente_staging_preserva_mudancas_locais_do_mesmo_arquivo()
    {
        Escrever("README.md", "versão em staging\n");
        Repo.Rodar("add", "--", "README.md");
        Escrever("README.md", "versão em staging\noutra alteração\n");
        Escrever("novo.txt", "fora do índice\n");
        var operacao = Commit();
        var opcoes = new OpcoesDeCommit("fix: staging", SomenteStaging: true);

        var previa = (await operacao.ListarAsync([Projeto])).Should().ContainSingle().Which;
        previa.Arquivos.Where(opcoes.Inclui).Select(a => a.Caminho).Should().Equal("README.md");
        var item = Unico(await operacao.ExecutarAsync(opcoes));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Arquivos.Should().Be(1);
        Repo.Rodar("show", "HEAD:README.md").Should().Be("versão em staging");
        Repo.Rodar("status", "--porcelain").Should().Contain(" M README.md").And.Contain("?? novo.txt");
        File.ReadAllText(Arquivo("README.md")).Should().Contain("outra alteração");
    }

    [Fact]
    public async Task Commit_somente_staging_avisa_quando_a_alteracao_so_existe_na_pasta()
    {
        Escrever("README.md", "alteração fora do índice\n");
        var head = Repo.Rodar("rev-parse", "HEAD");

        var item = Unico(await Commit().ExecutarAsync(new("fix: staging", SomenteStaging: true)));

        item.Situacao.Should().Be(Situacao.Aviso);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(head);
        Repo.Rodar("diff", "--cached").Should().BeEmpty();
    }

    [Fact]
    public async Task Commit_com_push_publica_a_branch_nova()
    {
        Repo.Rodar("checkout", "-b", "feat/nova");
        Escrever("README.md", "x\n");

        var item = Unico(await Commit().ExecutarAsync(new OpcoesDeCommit("fix: x", Push: true, PublicarNova: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Enviado.Should().BeTrue();
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/nova").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Commit_com_push_sem_autorizacao_deixa_a_branch_nova_local_e_avisa()
    {
        Repo.Rodar("switch", "-c", "feat/nova");
        Escrever("README.md", "x\n");

        var item = Unico(await Commit().ExecutarAsync(new("fix: só local", Push: true)));

        item.Situacao.Should().Be(Situacao.Aviso, item.Mensagem);
        item.Mensagem.Should().Contain("push ignorado").And.Contain("ainda não existe no origin");
        item.Dados!.Enviado.Should().BeFalse();
        UltimaMensagem.Should().Be("fix: só local");
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/nova").Should().BeEmpty();
    }

    [Fact]
    public async Task Commit_com_push_atualiza_branch_existente_sem_autorizacao_para_publicar_novas()
    {
        Repo.Rodar("switch", "-c", "feat/existente");
        Repo.Rodar("push", "-u", "origin", "feat/existente");
        Escrever("README.md", "x\n");

        var item = Unico(await Commit().ExecutarAsync(new("fix: existente", Push: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Enviado.Should().BeTrue();
        var head = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/existente").Should().StartWith(head);
    }

    [Fact]
    public async Task Commit_ignora_detached_e_operacao_em_andamento()
    {
        Repo.Rodar("checkout", "--detach");
        Escrever("README.md", "x\n");

        var item = Unico(await Commit().ExecutarAsync(new OpcoesDeCommit("fix: x")));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("detached");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Commit_lista_arquivos_e_cria_branch_antes_de_publicar(bool detached)
    {
        var original = Repo.BranchAtual;
        if (detached) Repo.Rodar("checkout", "--detach");
        var baseDoCommit = Repo.Rodar("rev-parse", "HEAD");
        var pasta = Path.Combine(Repo.Caminho, "imagens");
        Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(pasta, "ação.txt"), "nova\n");
        Escrever("README.md", "editado\n");
        var operacao = Commit();

        var previa = (await operacao.ListarAsync([Projeto])).Should().ContainSingle().Which;
        previa.PrecisaDeBranch.Should().Be(detached);
        previa.Arquivos.Select(a => a.Caminho).Should().BeEquivalentTo(["imagens/ação.txt", "README.md"]);

        var item = Unico(await operacao.ExecutarAsync(new("fix: alterações", IncluirNovos: true, Push: true, NovaBranch: "feat/do-commit", PublicarNova: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.BranchAtual.Should().Be("feat/do-commit");
        Repo.Rodar("rev-parse", original).Should().Be(baseDoCommit);
        Repo.Rodar("rev-parse", "HEAD^").Should().Be(baseDoCommit);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/do-commit").Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Commit_com_branch_existente_preserva_head_e_alteracoes(bool detached)
    {
        if (detached) Repo.Rodar("checkout", "--detach");
        var original = Repo.BranchAtual;
        Escrever("README.md", "alterado\n");
        var antes = Repo.Rodar("rev-parse", "HEAD");

        var item = Unico(await Commit().ExecutarAsync(new("fix: x", NovaBranch: "develop")));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(antes);
        Repo.BranchAtual.Should().Be(original);
        Repo.Rodar("status", "--porcelain").Should().Be(" M README.md");
    }

    [Fact]
    public async Task Hook_que_recusa_vira_erro_do_projeto()
    {
        Repo.Rodar("checkout", "-b", "feat");
        var hook = Path.Combine(Repo.Caminho, ".git", "hooks", "pre-commit");
        File.WriteAllText(hook, "#!/bin/sh\necho \"proibido pelo hook\" >&2\nexit 1\n");
        Escrever("README.md", "x\n");

        var item = Unico(await Commit().ExecutarAsync(new OpcoesDeCommit("fix: x")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("commit falhou");
    }

    [Fact]
    public async Task Convencao_de_commit_ligada_recusa_mensagem_fora_do_padrao()
    {
        var protecao = new ProtecaoDeBranches(new MemoriaDeProtecao(new ConfigDeProtecao { ValidarCommit = true }));
        var executor = new ExecutorComConvencaoDeCommit(new ExecutorDeOperacoes(), protecao);
        Escrever("README.md", "x\n");

        var resultado = await executor.ExecutarAsync(Commit(), new OpcoesDeCommit("mensagem solta"));

        resultado.EhOk.Should().BeFalse();
        Repo.Rodar("status", "--porcelain").Should().Contain("README.md");
    }

    [Fact]
    public void Ticket_e_sugerido_a_partir_da_branch()
    {
        SugestaoDeTicket.DaBranch("feature/vendas-123-tela").Should().Be("VENDAS-123 ");
        SugestaoDeTicket.DaBranch("main").Should().BeNull();
    }

    [Fact]
    public async Task Push_envia_commits_novos_e_publica_branch_nova()
    {
        Repo.Rodar("checkout", "-b", "feat/p");
        Repo.Commitar("p.txt", "p\n", "feat: p");

        var ignorado = Unico(await Push().ExecutarAsync(new OpcoesDePush()));
        ignorado.Situacao.Should().Be(Situacao.Aviso);
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/p").Should().BeEmpty();

        var item = Unico(await Push().ExecutarAsync(new OpcoesDePush(PublicarNova: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Publicada.Should().BeTrue();
        Repo.Rodar("ls-remote", "--heads", "origin", "feat/p").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Push_nao_envia_quando_o_origin_tem_commits_novos()
    {
        Repo.AvancarOrigin();
        Repo.Commitar("local.txt", "l\n", "local");
        var antes = Repo.Rodar("ls-remote", "origin", "main");

        var item = Unico(await Push(new RegrasDeProtecao([])).ExecutarAsync(new OpcoesDePush()));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("origin tem 1 commit");
        Repo.Rodar("ls-remote", "origin", "main").Should().Be(antes);
    }

    [Fact]
    public async Task Push_respeita_a_protecao_de_branches_e_nao_envia()
    {
        Repo.Commitar("local.txt", "l\n", "local na main");
        var antes = Repo.Rodar("ls-remote", "origin", "main");

        var item = Unico(await Push().ExecutarAsync(new OpcoesDePush()));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("protegida");
        Repo.Rodar("ls-remote", "origin", "main").Should().Be(antes);
    }

    [Fact]
    public async Task Push_forcado_so_roda_depois_da_confirmacao()
    {
        Repo.Rodar("checkout", "-b", "feat/f");
        Repo.Commitar("f.txt", "f\n", "feat: f");
        Repo.Rodar("push", "-u", "origin", "feat/f");
        Repo.Rodar("commit", "--amend", "-m", "feat: f reescrito");
        Dialogos.RespostaDaConfirmacao = false;

        var negado = await Push().ExecutarAsync(new OpcoesDePush(Forcar: true));
        negado.EhOk.Should().BeFalse();
        Dialogos.Previas.Should().ContainSingle(p => p.Titulo == "Push forçado");

        Dialogos.RespostaDaConfirmacao = true;
        var item = Unico(await Push().ExecutarAsync(new OpcoesDePush(Forcar: true)));
        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
    }
}

sealed class MemoriaDeProtecao(ConfigDeProtecao config) : IArmazenamento<ConfigDeProtecao>
{
    public string Arquivo => "memoria";

    public Resultado<ConfigDeProtecao> Carregar() => Resultado.Ok(config);

    public Resultado<Nada> Salvar(ConfigDeProtecao dados) => Resultado.Ok();
}
