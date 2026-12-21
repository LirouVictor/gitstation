using GitStation.Core.Estado;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.Fetch;
using GitStation.Core.Localizacao;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;

namespace GitStation.Tests.NucleoGit;

/// <summary>Worktrees: detecção pelos arquivos, leitura rica, criar nos três modos, remover com prévia revalidada e os lotes.</summary>
public sealed class WorktreesTests : NucleoGitBase
{
    GitAvancado Avancado => new(GitExec, Consultas, new ExploradorGit(GitExec));

    CriacaoDeWorktree Criacao => new(GitExec, Consultas, Avancado);

    LeitorDeWorktrees Leitor => new(GitExec, Avancado, new LeitorDeEstado(GitExec));

    RemocaoDeWorktree Remocao => new(GitExec, Avancado, Leitor);

    string Pasta(string nome) => Path.Combine(Repo.Raiz, "wt", nome);

    string NovaWorktree(string branch, string nome)
    {
        var pasta = Pasta(nome);
        Repo.Rodar("worktree", "add", "-b", branch, pasta);
        return pasta;
    }

    [Fact]
    public void Deteccao_liga_a_worktree_ao_principal_pelos_arquivos_e_le_bloqueio_e_branch_aberta()
    {
        var pasta = NovaWorktree("feature/a", "a");
        Repo.Rodar("worktree", "lock", "--reason", "disco externo", pasta);

        DeteccaoDeWorktree.PrincipalDe(pasta).Should().Be(Path.GetFullPath(Repo.Caminho));
        DeteccaoDeWorktree.PrincipalDe(Repo.Caminho).Should().BeNull("o principal tem uma pasta .git, não um arquivo");
        var registro = DeteccaoDeWorktree.Registradas(Repo.Caminho).Should().ContainSingle().Which;
        registro.Caminho.Should().Be(Path.GetFullPath(pasta));
        registro.Bloqueada.Should().BeTrue();
        registro.MotivoDoBloqueio.Should().Be("disco externo");
        registro.PastaExiste.Should().BeTrue();
        var abertas = DeteccaoDeWorktree.BranchesAbertas(Repo.Caminho);
        abertas["main"].Should().Be(Path.GetFullPath(Repo.Caminho));
        abertas["feature/a"].Should().Be(Path.GetFullPath(pasta));
    }

    [Fact]
    public void Resolvedor_poe_a_worktree_sob_o_principal_e_deixa_solta_a_que_nao_tem_o_principal_na_lista()
    {
        var pasta = NovaWorktree("feature/a", "a");
        var principal = Repo.ComoProjeto("loja", "web");
        var worktree = new Projeto("a", pasta);

        var (juntos, worktrees) = ResolvedorDeProjetos.SepararWorktrees([principal, worktree]);
        juntos.Should().ContainSingle().Which.Caminho.Should().Be(Repo.Caminho);
        var filha = worktrees.Should().ContainSingle().Which;
        filha.WorktreeDe.Should().Be(Repo.Caminho);
        filha.Grupos.Should().Equal("web");

        var (soltos, nenhuma) = ResolvedorDeProjetos.SepararWorktrees([worktree]);
        soltos.Should().ContainSingle().Which.WorktreeDe.Should().Be(Path.GetFullPath(Repo.Caminho));
        nenhuma.Should().BeEmpty();
    }

    [Fact]
    public async Task Configuracao_rele_worktrees_fora_da_thread_e_nao_publica_leitura_cancelada_superada_ou_anterior_ao_salvar()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-releitura-");
        try
        {
            var principal = Path.GetFullPath(Repo.Caminho);
            var config = new ConfiguracaoDeProjetos(new PastaDeDados(dados.FullName), () => new CatalogoDeProjetos { Repositorios = [principal] });
            var avisos = 0;
            config.Alterado += (_, _) => avisos++;
            var pasta = NovaWorktree("feature/a", "a");

            using (var fechando = new CancellationTokenSource())
            {
                await fechando.CancelAsync();
                await FluentActions.Awaiting(() => config.ReleWorktreesAsync(fechando.Token)).Should().ThrowAsync<OperationCanceledException>();
            }
            config.Worktrees.Should().BeEmpty("a leitura cancelada não publica");
            avisos.Should().Be(0);

            // A releitura começada depois supera a anterior: as duas terminam e a worktree nova é publicada uma vez só.
            var antiga = config.ReleWorktreesAsync();
            var nova = config.ReleWorktreesAsync();
            await Task.WhenAll(antiga, nova);
            config.Worktrees.Should().ContainSingle().Which.Caminho.Should().Be(Path.GetFullPath(pasta));
            avisos.Should().Be(1);
            await config.ReleWorktreesAsync();
            avisos.Should().Be(1, "nada mudou");

            // Salvar durante a leitura vence: a leitura antiga, que ainda vê a worktree, não a devolve para um projeto que saiu.
            var anteriorAoSalvar = config.ReleWorktreesAsync();
            config.Salvar(config.Catalogo with { Repositorios = [] }).EhOk.Should().BeTrue();
            await anteriorAoSalvar;
            config.Projetos.Should().BeEmpty();
            config.Worktrees.Should().BeEmpty();
            avisos.Should().Be(2, "só o Salvar avisou");
        }
        finally { dados.Delete(recursive: true); }
    }

    [Fact]
    public void Interpretar_worktrees_le_bloqueio_prunavel_e_detached_com_e_sem_motivo()
    {
        var texto = string.Join('\0', "worktree C:/r", "HEAD aaa", "branch refs/heads/main", "",
            "worktree C:/r.wt/x", "HEAD bbb", "detached", "locked build rodando", "",
            "worktree C:/r.wt/y", "HEAD ccc", "branch refs/heads/y", "prunable gitdir file points to non-existent location", "", "");

        var lista = GitAvancado.InterpretarWorktrees(texto);
        lista.Should().HaveCount(3);
        lista[0].Principal.Should().BeTrue();
        lista[1].Should().Match<WorktreeGit>(w => w.Detached && w.Bloqueada && w.MotivoDoBloqueio == "build rodando" && w.Branch == "");
        lista[2].Should().Match<WorktreeGit>(w => w.Prunavel && w.Branch == "y" && w.Nome == "y");
    }

    [Fact]
    public async Task Criar_nova_branch_copia_os_ignorados_escolhidos_e_recusa_pasta_ocupada()
    {
        Escrever(".gitignore", ".env\nlocal/\n");
        Repo.Rodar("add", ".gitignore");
        Repo.Rodar("commit", "-m", "ignora");
        Escrever(".env", "SEGREDO=1");
        Directory.CreateDirectory(Arquivo("local"));
        Escrever(Path.Combine("local", "a.json"), "{}");

        (await Criacao.IgnoradosAsync(Repo.Caminho)).Should().BeEquivalentTo(".env", "local/");
        var pasta = CriacaoDeWorktree.SugerirPasta(CriacaoDeWorktree.PadraoDaPasta, Repo.Caminho, "hotfix/frete");
        pasta.Should().Be(Path.Combine(Repo.Raiz, "w.worktrees", "hotfix-frete"));
        var plano = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.NovaBranch, "hotfix/frete", "develop", pasta)
        {
            Copiar = [".env", "local/", "../fora.txt"],
        });
        plano.EhOk.Should().BeTrue(plano.ToString());
        plano.Valor.Comando.ToString().Should().Contain("worktree add -b hotfix/frete --");

        var criada = await Criacao.CriarAsync(plano.Valor);
        criada.EhOk.Should().BeTrue(criada.ToString());
        File.ReadAllText(Path.Combine(pasta, ".env")).Should().Be("SEGREDO=1");
        File.Exists(Path.Combine(pasta, "local", "a.json")).Should().BeTrue();
        criada.Valor.Avisos.Should().ContainSingle().Which.Should().Contain("fora.txt");
        Repo.Rodar("-C", pasta, "rev-parse", "--abbrev-ref", "HEAD").Should().Be("hotfix/frete");
        Repo.Rodar("rev-parse", "hotfix/frete").Should().Be(Repo.Rodar("rev-parse", "develop"));

        var ocupada = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.NovaBranch, "outra", "", pasta));
        ocupada.EhOk.Should().BeFalse();
        var dentro = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.NovaBranch, "outra", "", Arquivo("sub")));
        dentro.Erro.Causa.Should().Be(Mensagens.Ler("WorktreePastaDentroDoRepositorio"));
    }

    [Fact]
    public async Task Criar_branch_existente_recusa_a_aberta_em_outra_pasta_e_remota_cria_a_local_rastreando()
    {
        NovaWorktree("feature/a", "a");
        var aberta = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.BranchExistente, "feature/a", "", Pasta("b")));
        aberta.EhOk.Should().BeFalse();
        aberta.Erro.Causa.Should().Contain("feature/a").And.Contain("a");

        Repo.Rodar("push", "origin", "main:refs/heads/so-remota");
        Repo.Rodar("fetch", "origin");
        var remota = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.BranchExistente, "origin/so-remota", "", Pasta("r")));
        remota.EhOk.Should().BeTrue(remota.ToString());
        remota.Valor.BranchLocal.Should().Be("so-remota");
        (await Criacao.CriarAsync(remota.Valor)).EhOk.Should().BeTrue();
        Repo.Rodar("rev-parse", "--abbrev-ref", "so-remota@{upstream}").Should().Be("origin/so-remota");

        var tag = Repo.Rodar("rev-parse", "HEAD");
        var revisao = await Criacao.PlanejarAsync(new PedidoDeWorktree(Repo.Caminho, ModoDaWorktree.Revisao, tag, "", Pasta("v")));
        revisao.Valor.Comando.Argumentos.Should().Contain("--detach");
        (await Criacao.CriarAsync(revisao.Valor)).EhOk.Should().BeTrue();
        Repo.Rodar("-C", Pasta("v"), "rev-parse", "--abbrev-ref", "HEAD").Should().Be("HEAD");
    }

    [Fact]
    public async Task Remover_guarda_as_alteracoes_num_stash_e_exclui_a_branch_com_backup_dos_commits_so_dela()
    {
        var pasta = NovaWorktree("feature/a", "a");
        Repo.Rodar("-C", pasta, "commit", "--allow-empty", "-m", "só nesta branch");
        File.WriteAllText(Path.Combine(pasta, "README.md"), "mudou\n");
        File.WriteAllText(Path.Combine(pasta, "novo.txt"), "novo\n");

        var previa = (await Remocao.PreverAsync(Repo.Caminho, pasta)).Valor;
        previa.Alterados.Should().Be(1);
        previa.NaoVersionados.Should().Be(1);
        previa.CommitsSoNela.Should().Be(1);
        var removida = await Remocao.RemoverAsync(previa, new OpcoesDeRemocao(DestinoDasAlteracoes.Stash, ExcluirBranch: true));

        removida.EhOk.Should().BeTrue(removida.ToString());
        Directory.Exists(pasta).Should().BeFalse();
        Repo.Rodar("stash", "list", "--format=%gs").Should().Contain("worktree a");
        Repo.Rodar("branch", "--list", "feature/a").Should().BeEmpty();
        removida.Valor.Backup.Should().Be("backup/worktree-a");
        Repo.Rodar("log", "-1", "--format=%s", "backup/worktree-a").Should().Be("só nesta branch");
        Repo.Rodar("ls-remote", "origin", "backup/*").Should().BeEmpty("o backup nunca vai ao origin");
    }

    [Fact]
    public async Task Remover_recusa_se_a_pasta_mudou_desde_a_previa_e_descartar_remove_com_force()
    {
        var pasta = NovaWorktree("feature/a", "a");
        var previa = (await Remocao.PreverAsync(Repo.Caminho, pasta)).Valor;
        File.WriteAllText(Path.Combine(pasta, "depois.txt"), "x");

        var recusada = await Remocao.RemoverAsync(previa, new OpcoesDeRemocao());
        recusada.EhOk.Should().BeFalse();
        recusada.Erro.Causa.Should().Be(Mensagens.Ler("WorktreeMudouDesdeAPrevia"));
        Directory.Exists(pasta).Should().BeTrue();

        var nova = (await Remocao.PreverAsync(Repo.Caminho, pasta)).Valor;
        (await Remocao.RemoverAsync(nova, new OpcoesDeRemocao(DestinoDasAlteracoes.Descartar))).EhOk.Should().BeTrue();
        Directory.Exists(pasta).Should().BeFalse();
        Repo.Rodar("stash", "list").Should().BeEmpty();
        Repo.Rodar("branch", "--list", "feature/a").Should().NotBeEmpty("sem pedir, a branch continua");
    }

    [Fact]
    public async Task Limpar_registro_tira_so_a_worktree_cuja_pasta_foi_apagada()
    {
        var pasta = NovaWorktree("feature/a", "a");
        NovaWorktree("feature/b", "b");
        Directory.Delete(pasta, recursive: true);

        var sem = (await Remocao.SemPastaAsync(Repo.Caminho)).Valor;
        sem.Should().ContainSingle().Which.Branch.Should().Be("feature/a");
        (await Remocao.LimparRegistrosAsync(Repo.Caminho, sem)).EhOk.Should().BeTrue();

        var restantes = (await Avancado.WorktreesAsync(Repo.Caminho)).Valor;
        restantes.Select(w => w.Branch).Should().BeEquivalentTo("main", "feature/b");
        Repo.Rodar("branch", "--list", "feature/a").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Leitor_detalha_arquivos_e_de_onde_a_branch_foi_criada()
    {
        var pasta = Pasta("c");
        Repo.Rodar("worktree", "add", "-b", "feature/c", pasta, "main");
        File.WriteAllText(Path.Combine(pasta, "README.md"), "um\ndois\n");
        var worktree = (await Leitor.ListarAsync(Repo.Caminho)).Valor.Single(w => !w.Principal);

        var detalhe = await Leitor.DetalharAsync(worktree);
        detalhe.PastaExiste.Should().BeTrue();
        detalhe.Arquivos.Should().ContainSingle().Which.Should().Match<ArquivoDaWorktree>(a => a.Situacao == "M" && a.Caminho == "README.md" && a.Adicionadas == 2);
        detalhe.CriadaAPartirDe.Should().StartWith("main");
        LeitorDeWorktrees.OrigemDoReflog("branch: Created from origin/main\u001f1700000000").Should().StartWith("origin/main");
    }

    [Fact]
    public void Copia_de_ignorados_recusa_caminho_que_escapa_da_pasta()
    {
        CopiaDeIgnorados.Seguro(Repo.Caminho, "config/.env").Should().NotBeNull();
        CopiaDeIgnorados.Seguro(Repo.Caminho, "../fora").Should().BeNull();
        CopiaDeIgnorados.Seguro(Repo.Caminho, @"C:\Windows\win.ini").Should().BeNull();
        CriacaoDeWorktree.NomeDaPasta("origin/feature/pix:1").Should().Be("feature-pix-1");
    }

    [Fact]
    public async Task Fetch_roda_uma_vez_por_repositorio_e_checkout_pula_a_branch_aberta_em_outra_worktree()
    {
        var pasta = NovaWorktree("feature/a", "a");
        var worktree = new Projeto("a", pasta) { WorktreeDe = Repo.Caminho };
        var projetos = new ProjetosEmMemoria([Projeto], [worktree]);
        projetos.Marcar(Projeto.Caminho, true);
        projetos.Marcar(pasta, true);

        new FetchEmLote(projetos, Dialogos, Progresso, GitExec).ProjetosAlvo(new()).Should().ContainSingle();

        var checkout = new GitStation.Core.Operacoes.Checkout.CheckoutEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas,
            new GitStation.Core.Operacoes.Checkout.AutoStash(GitExec, Consultas), avancado: Avancado);
        var item = Unico(await checkout.ExecutarAsync(new GitStation.Core.Operacoes.Checkout.OpcoesDeCheckout("feature/a")));
        item.Situacao.Should().Be(Situacao.Aviso);
        GitAvancado.MesmaPasta(item.Dados!.AbertaEm!.Caminho, pasta).Should().BeTrue(item.Dados.AbertaEm.Caminho);
        Repo.BranchAtual.Should().Be("main");
    }

    [Fact]
    public async Task Lote_usa_a_base_pedida_ou_a_padrao_e_abre_a_branch_que_ja_existe()
    {
        var lote = new NovaWorktreeEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas, Criacao);
        var mae = Path.Combine(Repo.Raiz, "conjunto");

        var semBase = await lote.PlanejarAsync(Projeto, new OpcoesDeWorktreeEmLote("hotfix/x", "release/9", mae));
        semBase.Aviso.Should().Contain("release/9");
        semBase.Plano.EhOk.Should().BeTrue(semBase.Plano.ToString());
        semBase.Pasta.Should().Be(Path.Combine(mae, "projeto-teste"));

        var existente = await lote.PlanejarAsync(Projeto, new OpcoesDeWorktreeEmLote("develop", "", mae));
        existente.Aviso.Should().Be(Mensagens.Formatar("WorktreeLoteBranchExiste", "develop"));
        existente.Plano.Valor.BranchLocal.Should().Be("develop");

        Unico(await lote.ExecutarAsync(new OpcoesDeWorktreeEmLote("hotfix/x", "develop", mae))).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("rev-parse", "hotfix/x").Should().Be(Repo.Rodar("rev-parse", "develop"));
    }

    [Fact]
    public async Task Remover_em_lote_so_age_nas_worktrees_marcadas_com_a_previa_congelada()
    {
        var pasta = NovaWorktree("feature/a", "a");
        File.WriteAllText(Path.Combine(pasta, "novo.txt"), "x");
        var projetos = new ProjetosEmMemoria([Projeto], [new Projeto("a", pasta) { WorktreeDe = Repo.Caminho }]);
        projetos.Marcar(Projeto.Caminho, true);
        projetos.Marcar(pasta, true);
        var lote = new RemoverWorktreesEmLote(projetos, Dialogos, Progresso, Remocao);

        var item = Unico(await lote.ExecutarAsync(new OpcoesDeRemocaoEmLote()));
        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Dialogos.Previas.Should().ContainSingle().Which.Detalhes.Should().ContainSingle().Which.Should().Contain("1 não versionado");
        Directory.Exists(pasta).Should().BeFalse();
        Directory.Exists(Repo.Caminho).Should().BeTrue();
        Repo.Rodar("stash", "list", "--format=%gs").Should().Contain("worktree a");
    }

    [Fact]
    public void Editor_monta_os_argumentos_com_a_pasta_e_recusa_executavel_que_nao_existe()
    {
        var pasta = @"C:\x\minha pasta";
        EditorDaPasta.Argumentos("{pasta}", pasta).Should().Equal(pasta);
        EditorDaPasta.Argumentos("", pasta).Should().Equal(pasta);
        EditorDaPasta.Argumentos("--new-window \"{pasta}\"", pasta).Should().Equal("--new-window", pasta);
        EditorDaPasta.Argumentos("-n", pasta).Should().Equal(new[] { "-n", pasta }, "sem {pasta}, a pasta vai no fim");

        EditorDaPasta.Validar("").Should().BeNull();
        EditorDaPasta.Validar(Path.Combine(Repo.Raiz, "nao-existe.exe")).Should().NotBeNull();
        EditorDaPasta.Validar("editor.exe").Should().NotBeNull("caminho relativo não serve");
        var semEditor = new GitStation.Core.Configuracoes.ConfiguracoesGerais
        {
            Caminhos = new() { Editor = Path.Combine(Repo.Raiz, "nao-existe.exe") },
        };
        semEditor.Validar()!.Causa.Should().Contain("nao-existe.exe");
    }
}
