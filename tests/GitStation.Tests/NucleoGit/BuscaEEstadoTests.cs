using GitStation.Core.Estado;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.BuscarCommit;

namespace GitStation.Tests.NucleoGit;

public sealed class BuscaEEstadoTests : NucleoGitBase
{
    BuscarCommitEmLote Busca() => new(Projetos, Dialogos, Progresso, GitExec, new LeitorDeHistorico(GitExec));

    [Fact]
    public async Task Busca_por_mensagem_sem_diferenciar_caixa_e_mostra_as_branches()
    {
        Repo.Rodar("checkout", "-b", "f1");
        Repo.Commitar("a.txt", "a", "VENDAS-55 ajuste");

        var dados = Unico(await Busca().ExecutarAsync(new OpcoesDeBuscaDeCommit("vendas-55"))).Dados!;

        var achado = dados.Achados.Single();
        achado.Commit.Assunto.Should().Be("VENDAS-55 ajuste");
        achado.Branches.Should().Contain("f1");
    }

    [Fact]
    public async Task Busca_por_hash_acha_o_commit_exato()
    {
        var hash = Repo.Rodar("rev-parse", "HEAD");

        var dados = Unico(await Busca().ExecutarAsync(new OpcoesDeBuscaDeCommit(hash[..10]))).Dados!;

        dados.Achados.Single().Commit.Hash.Should().Be(hash);
    }

    [Fact]
    public async Task Busca_sem_resultado_e_ok_e_vazia()
    {
        var item = Unico(await Busca().ExecutarAsync(new OpcoesDeBuscaDeCommit("nao-existe-xyz")));

        item.Situacao.Should().Be(Situacao.Ok);
        item.Dados!.Achados.Should().BeEmpty();
    }

    [Fact]
    public async Task Busca_com_fetch_encontra_commit_novo_no_origin_sem_trocar_de_branch()
    {
        Repo.AvancarOrigin();
        Repo.Rodar("checkout", "develop");
        var busca = Busca();

        Unico(await busca.ExecutarAsync(new("Commit remoto"))).Dados!.Achados.Should().BeEmpty();
        var item = Unico(await busca.ExecutarAsync(new("Commit remoto", Fetch: true)));

        item.Situacao.Should().Be(Situacao.Ok);
        item.Dados!.Achados.Should().ContainSingle().Which.Branches.Should().Contain("origin/main");
        Repo.BranchAtual.Should().Be("develop");
    }

    [Fact]
    public async Task Fetch_com_falha_avisa_e_mantem_os_commits_disponiveis_localmente()
    {
        Repo.Commitar("a.txt", "a", "Alteração local");
        Repo.Rodar("remote", "set-url", "origin", Path.Combine(Repo.Raiz, "nao-existe"));

        var item = Unico(await Busca().ExecutarAsync(new("Alteração local", Fetch: true)));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("fetch falhou").And.Contain("referências locais");
        item.Dados!.Achados.Should().ContainSingle().Which.Commit.Assunto.Should().Be("Alteração local");
    }

    [Fact]
    public async Task Termo_vazio_nao_executa()
    {
        (await Busca().ExecutarAsync(new OpcoesDeBuscaDeCommit(" "))).EhOk.Should().BeFalse();
    }

    LeitorDeEstado Leitor() => new(GitExec);

    [Fact]
    public async Task Estado_separa_alteracao_versionada_de_arquivo_novo()
    {
        Escrever("README.md", "x\n");
        Escrever("n.txt", "x\n");

        var estado = await Leitor().LerAsync(Projeto);

        estado.Branch.Should().Be("main");
        estado.Alteracoes.Should().Be(1);
        estado.NaoVersionados.Should().Be(1);
    }

    [Fact]
    public async Task So_arquivo_novo_nao_conta_como_alteracao()
    {
        Escrever("so-novo.txt", "x\n");

        var estado = await Leitor().LerAsync(Projeto);

        estado.Alteracoes.Should().Be(0);
        estado.NaoVersionados.Should().Be(1);
    }

    [Fact]
    public async Task Estado_conta_os_stashes_e_a_data_do_mais_antigo_sem_processo_git()
    {
        (await Leitor().LerAsync(Projeto)).Stashes.Should().BeNull();
        Escrever("README.md", "um\n");
        Repo.Rodar("stash");
        Escrever("README.md", "dois\n");
        Repo.Rodar("stash");

        var stashes = (await Leitor().LerAsync(Projeto)).Stashes!;

        stashes.Quantidade.Should().Be(2);
        stashes.MaisAntigo.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
        Repo.Rodar("stash", "drop");
        (await Leitor().LerAsync(Projeto)).Stashes!.Quantidade.Should().Be(1, "o drop reescreve o reflog do stash");
        Repo.Rodar("stash", "drop");
        (await Leitor().LerAsync(Projeto)).Stashes.Should().BeNull();
    }

    [Fact]
    public void Reflog_do_stash_da_a_quantidade_e_a_entrada_mais_antiga()
    {
        var stashes = StashesGuardados.Interpretar(
        [
            "0000 aaaa Ana <ana@x> 1700000000 -0300\tWIP on main: primeiro",
            "aaaa bbbb Ana <ana@x> 1700500000 -0300\tOn main: segundo",
            "",
        ])!;

        stashes.Quantidade.Should().Be(2);
        stashes.MaisAntigo.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1700000000));
        StashesGuardados.Interpretar([]).Should().BeNull();
        StashesGuardados.Interpretar(["linha sem data"])!.MaisAntigo.Should().Be(DateTimeOffset.MinValue);
    }

    [Fact]
    public async Task Estado_detached_traz_o_head_curto()
    {
        Repo.Rodar("checkout", "--detach");

        var estado = await Leitor().LerAsync(Projeto);

        estado.Detached.Should().BeTrue();
        estado.Head.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Estado_conta_commits_a_frente_e_atras_do_origin()
    {
        Repo.Commitar("a1.txt", "a", "a1");
        Repo.AvancarOrigin();
        await Consultas.AtualizarRefsAsync(Repo.Caminho);

        var estado = await Leitor().LerAsync(Projeto);

        estado.TemUpstream.Should().BeTrue();
        (estado.Ahead, estado.Behind).Should().Be((1, 1));
    }

    [Fact]
    public async Task Estado_mostra_operacao_em_andamento()
    {
        Repo.Rodar("checkout", "-b", "feat");
        Repo.Commitar("README.md", "feat\n", "feat");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("README.md", "main\n", "main");
        var cherry = await GitExec.ExecutarBrutoAsync(Git.Em(Repo.Caminho).Comando("cherry-pick").Argumento("feat"));
        cherry.Sucesso.Should().BeFalse();

        (await Leitor().LerAsync(Projeto)).Operacao.Should().Be("cherry-pick em andamento");
    }

    [Fact]
    public async Task Pasta_que_nao_e_repositorio_vira_falha_e_a_leitura_em_lote_segue()
    {
        var vazia = new Projeto("vazia", Path.Combine(Repo.Raiz, "vazia"));

        var estados = await Leitor().LerTodosAsync([vazia, Projeto]);

        estados[0].Falha.Should().Be("pasta não encontrada");
        estados[1].Branch.Should().Be("main");
    }

    [Fact]
    public async Task Sugestoes_de_branches_nao_trazem_head_e_as_bases_trazem_origin_e_tags()
    {
        Repo.Rodar("tag", "v1");
        var sugestoes = new SugestoesDeBranches(GitExec);

        var bases = await sugestoes.BasesAsync([Projeto]);

        bases.Should().Contain(["main", "develop", "origin/develop", "v1"]).And.NotContain(["HEAD", "origin/HEAD"]);
    }
    [Fact]
    public async Task Historico_de_head_nao_intercala_commits_de_outras_branches()
    {
        var branch = Repo.Rodar("branch", "--show-current");
        var head = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("checkout", "-b", "outra-branch");
        Repo.Commitar("outra.txt", "outra\n", "commit de outra branch");
        var outro = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("checkout", branch);
        var leitor = new LeitorDeHistorico(GitExec);

        var atual = await leitor.LerAsync(Repo.Caminho, "HEAD");
        var todas = await leitor.LerAsync(Repo.Caminho);

        atual.Valor[0].Hash.Should().Be(head);
        atual.Valor.Should().NotContain(c => c.Hash == outro);
        todas.Valor.Should().Contain(c => c.Hash == outro);
    }

    [Fact]
    public async Task Historico_filtra_por_branch_e_identifica_ancestrais_sem_referencia_na_ponta()
    {
        var ancestral = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("checkout", "-b", "feature/relatorio");
        Repo.Commitar("relatorio.txt", "relatório\n", "Commit da feature");
        Repo.Rodar("remote", "rename", "origin", "equipe");
        Repo.Rodar("push", "-u", "equipe", "feature/relatorio");
        var ponta = Repo.Rodar("rev-parse", "HEAD");
        var leitor = new LeitorDeHistorico(GitExec);

        var revisoes = await new SugestoesDeBranches(GitExec).RevisoesAsync([Projeto]);
        revisoes.Should().Contain(["feature/relatorio", "equipe/feature/relatorio"]).And.NotContain("equipe/HEAD");
        var filtrado = (await leitor.LerAsync(Repo.Caminho, "equipe/feature/relatorio")).Valor;
        filtrado.Select(c => c.Hash).Should().Equal(ponta, ancestral);
        filtrado.Single(c => c.Hash == ancestral).Refs.Should().NotContain("feature/relatorio");
        var mapa = (await leitor.MontarMapaAsync(Repo.Caminho)).Valor;
        mapa.De(ancestral).Should().Contain(["feature/relatorio", "equipe/feature/relatorio", "main"]);
        mapa.De(ponta).Should().BeEquivalentTo(["feature/relatorio", "equipe/feature/relatorio"]);
    }

}
