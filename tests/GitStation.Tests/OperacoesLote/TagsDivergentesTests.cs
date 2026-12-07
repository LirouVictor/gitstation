using GitStation.Core.Localizacao;
using GitStation.Core.Operacoes.Fetch;
using GitStation.Core.Operacoes.Tags;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

/// <summary>Tag local que aponta para outro commit que a do origin: o git não a move sozinho ("would clobber existing tag").</summary>
public sealed class TagsDivergentesTests : NucleoGitBase
{
    readonly string _antigo;
    readonly string _novo;

    public TagsDivergentesTests()
    {
        // v1 anotada e v2 leve, publicadas; depois alguém as move no origin para um commit novo.
        Repo.Rodar("tag", "-a", "v1", "-m", "versão 1");
        Repo.Rodar("tag", "v2");
        Repo.Rodar("push", "origin", "v1", "v2");
        _antigo = Repo.Rodar("rev-parse", "HEAD");
        _novo = MoverNoOrigin("v1", "v2");
    }

    // Commit novo só no origin (a cópia local volta para onde estava) e as tags apontando para ele lá.
    string MoverNoOrigin(params string[] tags)
    {
        Repo.Commitar("movida.txt", Guid.NewGuid().ToString(), "Commit da tag movida");
        var commit = Repo.Rodar("rev-parse", "HEAD");
        foreach (var tag in tags)
        {
            Repo.Rodar("tag", "-a", "-f", "-m", "movida", "temporaria", commit);
            Repo.Rodar("push", "-f", "origin", $"refs/tags/temporaria:refs/tags/{tag}");
            Repo.Rodar("tag", "-d", "temporaria");
        }

        Repo.Rodar("reset", "--hard", "HEAD~1");
        return commit;
    }

    string CommitDaTag(string tag) => Repo.Rodar("rev-parse", tag + "^{commit}");

    [Fact]
    public async Task Fetch_com_tags_avisa_a_tag_movida_com_os_dois_commits_e_traz_as_branches()
    {
        Repo.AvancarOrigin();
        var op = new FetchEmLote(Projetos, Dialogos, Progresso, GitExec);

        var item = Unico(await op.ExecutarAsync(new OpcoesDeFetch(Tags: true)));

        item.Situacao.Should().Be(Situacao.Aviso, "a tag recusada não é falha do fetch");
        item.Mensagem.Should().Contain("v1").And.Contain(_antigo[..9]).And.Contain(_novo[..9]).And.Contain("Commit da tag movida");
        CommitDaTag("v1").Should().Be(_antigo, "o fetch nunca move a tag local");
        Repo.Rodar("log", "-1", "--format=%s", "origin/main").Should().Be("Commit remoto", "as branches vieram");
    }

    [Fact]
    public void A_recusa_do_git_e_reconhecida_com_mensagem_clara()
    {
        const string saida = "From github.com:org/repo\n ! [rejected]        9.061-9    -> 9.061-9  (would clobber existing tag)\n";

        FalhasDoGit.TagsRecusadas(saida).Should().Equal("9.061-9");
        var falha = FalhasDoGit.Reconhecer(saida);
        falha.Tipo.Should().Be(TipoDeFalhaGit.TagDivergente);
        falha.Mensagem.Should().Contain("9.061-9");
        var erro = GitErros.Classificar(Git.Em(Repo.Caminho).Comando("fetch"), new SaidaProcesso(1, [], System.Text.Encoding.UTF8.GetBytes(saida), TimeSpan.Zero));
        erro.Causa.Should().Be(Mensagens.Ler("GitTagDivergente"));
        erro.AcaoSugerida.Should().Be(Mensagens.Ler("GitUseAtualizarTags"));
    }

    [Fact]
    public async Task Atualizar_move_so_a_tag_marcada_e_guarda_a_antiga_em_backup_local()
    {
        var op = new AtualizarTagsEmLote(Projetos, Dialogos, Progresso, GitExec);
        var previa = await op.ListarAsync(Projetos.Marcados);
        previa.Itens.Select(i => i.Tag.Nome).Should().Equal("v1", "v2");
        var v1 = previa.Itens.Single(i => i.Tag.Nome == "v1");
        (v1.Tag.Local.Hash, v1.Tag.Origin.Hash).Should().Be((_antigo, _novo), "a anotada compara o commit (^{}), não o objeto da tag");

        var item = Unico(await op.ExecutarAsync(new OpcoesDeAtualizarTags(previa.Itens, [v1.Chave])));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Dialogos.Previas.Should().ContainSingle(p => p.Destrutiva);
        CommitDaTag("v1").Should().Be(_novo);
        CommitDaTag("v2").Should().Be(_antigo, "só a marcada muda; nunca todas as tags");
        var backup = item.Dados!.Backups.Should().ContainSingle().Subject;
        backup.Should().StartWith("backup/tag-v1-");
        Repo.Rodar("rev-parse", backup).Should().Be(_antigo);
        Repo.Rodar("ls-remote", "--heads", "origin", "backup/*").Should().BeEmpty("o backup fica só neste computador");
    }

    [Fact]
    public async Task Tag_que_mudou_de_novo_entre_a_previa_e_a_execucao_e_recusada_sem_mexer_em_nada()
    {
        var op = new AtualizarTagsEmLote(Projetos, Dialogos, Progresso, GitExec);
        var previa = await op.ListarAsync(Projetos.Marcados);
        var v1 = previa.Itens.Single(i => i.Tag.Nome == "v1");
        MoverNoOrigin("v1");

        var item = Unico(await op.ExecutarAsync(new OpcoesDeAtualizarTags(previa.Itens, [v1.Chave])));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("v1");
        CommitDaTag("v1").Should().Be(_antigo);
        Repo.Rodar("branch", "--list", "backup/*").Should().BeEmpty();
    }

    [Fact]
    public async Task Checkout_de_tag_divergente_pergunta_e_manter_a_local_nao_muda_a_tag()
    {
        Dialogos.RespostaDaConfirmacao = false;

        var item = Unico(await Checkout().ExecutarAsync(new("v1")));

        Dialogos.Previas.Should().ContainSingle(p => p.Titulo.Contains("v1"));
        var pergunta = Dialogos.Previas.Single();
        (pergunta.Confirmar, pergunta.Recusar).Should().Be((Mensagens.Ler("TagUsarDoOrigin"), Mensagens.Ler("TagManterLocal")));
        pergunta.Detalhes.Should().HaveCount(2);
        pergunta.Detalhes[0].Should().Contain(_antigo.Substring(0, 9));
        pergunta.Detalhes[1].Should().Contain(_novo.Substring(0, 9));
        item.Mensagem.Should().Contain(Mensagens.Formatar("TagMantidaLocal", "v1", _antigo[..9]));
        Repo.Rodar("rev-parse", "HEAD").Should().Be(_antigo);
        CommitDaTag("v1").Should().Be(_antigo);
    }

    [Fact]
    public async Task Checkout_de_tag_divergente_usando_a_do_origin_atualiza_com_backup_e_vai_para_o_commit_novo()
    {
        var item = Unico(await Checkout().ExecutarAsync(new("v1")));

        Dialogos.Previas.Should().ContainSingle();
        Repo.Rodar("rev-parse", "HEAD").Should().Be(_novo, item.Mensagem);
        CommitDaTag("v1").Should().Be(_novo);
        Repo.Rodar("branch", "--list", "backup/tag-v1-*").Should().NotBeEmpty();
        item.Mensagem.Should().Contain("backup/tag-v1-");
    }

    [Fact]
    public async Task Checkout_de_tag_igual_a_do_origin_nao_pergunta()
    {
        Repo.Rodar("tag", "v3");
        Repo.Rodar("push", "origin", "v3");

        Unico(await Checkout().ExecutarAsync(new("v3")));

        Dialogos.Previas.Should().BeEmpty();
        Repo.Rodar("rev-parse", "HEAD").Should().Be(_antigo);
    }
}
