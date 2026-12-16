namespace GitStation.Core.Repos;

/// <summary>Perguntas e passos pequenos que todas as operações fazem ao git.</summary>
public sealed class ConsultasGit(IGit git)
{
    /// <summary>Tempo para comandos que dependem da rede ou percorrem o histórico inteiro.</summary>
    public static readonly TimeSpan TempoLongo = TimeSpan.FromMinutes(30);

    public static bool EhRepositorio(string pasta)
    {
        var marcador = Path.Combine(pasta, ".git");
        return Directory.Exists(marcador) || File.Exists(marcador);
    }

    /// <summary>Nome da branch atual; vazio em detached HEAD.</summary>
    public async Task<string> BranchAtualAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("branch").Opcao("--show-current"), cancelar)).PrimeiraLinha().Trim();

    public async Task<string> HeadCurtoAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("--short").Argumento("HEAD"), cancelar)).PrimeiraLinha();

    /// <summary>Hash completo de HEAD quando está destacado e aponta para um commit.</summary>
    public async Task<string?> HeadDestacadoAsync(string repo, CancellationToken cancelar = default)
    {
        var simbolica = await Bruto(Git.Em(repo).Comando("symbolic-ref").Opcao("--quiet").Argumento("HEAD"), cancelar);
        if (simbolica is not { CodigoDeSaida: 1, Cancelado: false, Expirou: false, FalhaAoIniciar: null }) return null;

        var head = await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Argumento("HEAD^{commit}"), cancelar);
        return head.Sucesso && head.PrimeiraLinha().Trim() is { Length: > 0 } hash ? hash : null;
    }

    public async Task<bool> RefExisteAsync(string repo, string refCompleta, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("show-ref").Opcao("--verify").Opcao("--quiet").Argumento(refCompleta), cancelar)).Sucesso;

    public async Task<bool> BranchExisteAsync(string repo, string nome, CancellationToken cancelar = default) =>
        await RefExisteAsync(repo, "refs/heads/" + nome, cancelar) || await RefExisteAsync(repo, "refs/remotes/origin/" + nome, cancelar);

    /// <summary>Para refs especiais como <c>MERGE_HEAD</c> e <c>CHERRY_PICK_HEAD</c>.</summary>
    public async Task<bool> RefVerificaAsync(string repo, string nome, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("-q").Opcao("--verify").Argumento(nome), cancelar)).Sucesso;

    /// <summary>Hash do topo da pilha de stash; vazio se não há stash.</summary>
    public async Task<string> TopoDoStashAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("-q").Opcao("--verify").Argumento("refs/stash"), cancelar)).PrimeiraLinha();

    public async Task<string> StatusCurtoAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("status").Opcao("--short"), cancelar)).Texto.TrimEnd();

    public async Task<IReadOnlyList<string>> PendenciasAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("status").Opcao("--porcelain"), cancelar)).Linhas();

    public async Task<bool> TemConflitoAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("diff").Opcao("--name-only").Opcao("--diff-filter=U"), cancelar)).Linhas().Count > 0;

    /// <summary>Verdadeiro se não há nada no índice (depois de resolver um conflito, o commit ficaria vazio).</summary>
    public async Task<bool> IndiceVazioAsync(string repo, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("diff").Opcao("--cached").Opcao("--quiet"), cancelar)).Sucesso;

    public async Task<bool> EhAncestralAsync(string repo, string ancestral, string descendente, CancellationToken cancelar = default) =>
        (await Bruto(Git.Em(repo).Comando("merge-base").Opcao("--is-ancestor").Argumento(ancestral).Argumento(descendente), cancelar)).Sucesso;

    public async Task<bool> RebaseEmAndamentoAsync(string repo, CancellationToken cancelar = default)
    {
        foreach (var pasta in new[] { "rebase-merge", "rebase-apply" })
        {
            var caminho = (await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento(pasta), cancelar)).PrimeiraLinha();
            if (caminho.Length > 0 && Directory.Exists(Path.GetFullPath(caminho, repo))) return true;
        }

        return false;
    }

    /// <summary>
    /// <c>git am</c> parado: ele usa a mesma pasta <c>rebase-apply</c> do rebase antigo, e só o arquivo <c>applying</c> o distingue.
    /// </summary>
    public async Task<bool> AmEmAndamentoAsync(string repo, CancellationToken cancelar = default)
    {
        var caminho = (await Bruto(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento("rebase-apply/applying"), cancelar)).PrimeiraLinha();
        return caminho.Length > 0 && File.Exists(Path.GetFullPath(caminho, repo));
    }

    /// <summary>Descrição da operação pela metade (git am, rebase, cherry-pick, merge) ou vazio.</summary>
    public async Task<string> OperacaoEmAndamentoAsync(string repo, CancellationToken cancelar = default)
    {
        if (await AmEmAndamentoAsync(repo, cancelar)) return Mensagens.Ler("EmAndamentoAm");
        if (await RebaseEmAndamentoAsync(repo, cancelar)) return Mensagens.Ler("EmAndamentoRebase");
        if (await RefVerificaAsync(repo, "CHERRY_PICK_HEAD", cancelar)) return Mensagens.Ler("EmAndamentoCherryPick");
        if (await RefVerificaAsync(repo, "REVERT_HEAD", cancelar)) return Mensagens.Ler("EmAndamentoRevert");
        return await RefVerificaAsync(repo, "MERGE_HEAD", cancelar) ? Mensagens.Ler("EmAndamentoMerge") : "";
    }

    /// <summary>
    /// Branches e tags do remoto. Falha é ignorada: sem rede, a operação segue com o que já tem. Um fetch só, com branches e
    /// tags: eram dois, e cada um abria nova conexão SSH com o servidor. O <c>--prune</c> não apaga tags locais quando elas vêm
    /// por <c>--tags</c> (só com <c>--prune-tags</c>), então o efeito é o mesmo.
    /// </summary>
    /// <returns>
    /// As tags que o git recusou por já existirem aqui em outro commit (o resto foi atualizado). Sem <c>--quiet</c>: com ele o
    /// git cala as linhas "would clobber existing tag" e só sobra o código de saída.
    /// </returns>
    public async Task<IReadOnlyList<string>> AtualizarRefsAsync(string repo, CancellationToken cancelar = default)
    {
        var saida = await Bruto(Git.Em(repo).Comando("fetch").Opcao("--all").Opcao("--prune").Opcao("--tags").ComTimeout(TempoLongo), cancelar);
        return saida.Sucesso ? [] : FalhasDoGit.TagsRecusadas(saida.TextoErro);
    }

    public async Task<bool> NomeDeBranchValidoAsync(string nome, CancellationToken cancelar = default) =>
        !string.IsNullOrWhiteSpace(nome) &&
        (await Bruto(Git.Em(Path.GetTempPath()).Comando("check-ref-format").Opcao("--branch").Argumento(nome), cancelar)).Sucesso;

    /// <summary>Checkout: branch local, depois origin, depois tag.</summary>
    public async Task<RefResolvida?> ResolverCheckoutAsync(string repo, string nome, CancellationToken cancelar = default)
    {
        if (await RefExisteAsync(repo, "refs/heads/" + nome, cancelar)) return new(nome, TipoDeRef.BranchLocal);
        if (await RefExisteAsync(repo, "refs/remotes/origin/" + nome, cancelar)) return new("origin/" + nome, TipoDeRef.BranchEmOrigin);
        return await ResolverTagAsync(repo, nome, cancelar);
    }

    /// <summary>Base de uma branch nova: origin, depois local, depois tag; "origin/x" é exatamente o remoto.</summary>
    public async Task<RefResolvida?> ResolverBaseAsync(string repo, string nome, CancellationToken cancelar = default)
    {
        if (nome.StartsWith("origin/", StringComparison.Ordinal) && nome.Length > 7 &&
            !await RefExisteAsync(repo, "refs/heads/" + nome, cancelar) && await RefExisteAsync(repo, "refs/remotes/" + nome, cancelar))
            return new(nome, TipoDeRef.BranchEmOrigin);

        if (await RefExisteAsync(repo, "refs/remotes/origin/" + nome, cancelar)) return new("origin/" + nome, TipoDeRef.BranchEmOrigin);
        if (await RefExisteAsync(repo, "refs/heads/" + nome, cancelar)) return new("refs/heads/" + nome, TipoDeRef.BranchLocal);
        return await ResolverTagAsync(repo, nome, cancelar);
    }

    /// <summary>
    /// A saída de <paramref name="origem"/> vai, em bytes, para a entrada de <paramref name="destino"/>. A linha em branco na
    /// frente é obrigatória: com o console em UTF-8 a assinatura (BOM) entrava no início e o <c>git patch-id</c> devolvia o
    /// commit zerado, o que fazia o cherry-pick ignorar ou duplicar commits.
    /// </summary>
    public async Task<SaidaProcesso> EncadearAsync(GitArgs origem, GitArgs destino, CancellationToken cancelar = default)
    {
        var saida = await Bruto(origem, cancelar);
        return await Bruto(destino.ComEntrada([(byte)'\n', .. saida.Saida]), cancelar);
    }

    /// <summary>
    /// Um <c>git log</c> para vários commits, pela entrada padrão: no Windows cada processo git custa ~50 ms, e um por commit
    /// somava segundos. Devolve, por hash completo, o texto de <paramref name="formato"/>. Commit que não existe aqui fica de fora
    /// (<c>--ignore-missing</c>). O primeiro hash vai duas vezes: se o console puser a assinatura UTF-8 (BOM) no começo da
    /// entrada, só a primeira cópia se perde (ver <see cref="EncadearAsync"/>).
    /// </summary>
    /// <param name="opcoes">Opções extras do log, como <c>--date=short</c>.</param>
    public async Task<IReadOnlyDictionary<string, string>> CommitsAsync(
        string repo, IEnumerable<string> hashes, string formato, IEnumerable<string>? opcoes = null, CancellationToken cancelar = default)
    {
        var lista = hashes.Where(h => h.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var lidos = new Dictionary<string, string>(StringComparer.Ordinal);
        if (lista.Length == 0) return lidos;
        var args = Git.Em(repo).Comando("log").Opcao("--no-walk=unsorted").Opcao("--ignore-missing").Opcao("--stdin");
        foreach (var opcao in opcoes ?? []) args = args.Opcao(opcao);
        var entrada = System.Text.Encoding.ASCII.GetBytes(lista[0] + "\n" + string.Join('\n', lista) + "\n");
        var saida = await Bruto(args.Opcao("--format=%H%x00" + formato + "%x1e").ComEntrada(entrada).ComTimeout(TempoLongo), cancelar);
        if (!saida.Sucesso) return lidos;
        foreach (var registro in saida.Texto.Split('\x1e'))
        {
            var partes = registro.TrimStart('\n', '\r').Split('\0', 2);
            if (partes.Length == 2 && partes[0].Length >= 7) lidos[partes[0]] = partes[1].TrimEnd('\n', '\r');
        }
        return lidos;
    }

    async Task<RefResolvida?> ResolverTagAsync(string repo, string nome, CancellationToken cancelar) =>
        await RefExisteAsync(repo, "refs/tags/" + nome, cancelar) ? new("refs/tags/" + nome, TipoDeRef.Tag) : null;

    Task<SaidaProcesso> Bruto(GitArgs args, CancellationToken cancelar) => git.ExecutarBrutoAsync(args, cancelar);
}
