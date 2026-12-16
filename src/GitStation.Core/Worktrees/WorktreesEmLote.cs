namespace GitStation.Core.Worktrees;

/// <param name="Branch">Branch nova (ou existente, que é aberta) igual em todos.</param>
/// <param name="Base">De onde a branch nova parte; onde não existir, a branch padrão do projeto.</param>
/// <param name="PastaMae">Cada worktree vai em <c>PastaMae\&lt;projeto&gt;</c>.</param>
public sealed record OpcoesDeWorktreeEmLote(string Branch, string Base, string PastaMae)
{
    /// <summary>Arquivos ignorados a copiar, por pasta do principal.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Copiar { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
}

/// <param name="BaseUsada">A base que vale neste projeto (a pedida ou a padrão).</param>
/// <param name="Aviso">"não tem release/1.4: usa main", "a branch já existe: abre a existente"; vazio se nada.</param>
public sealed record PlanoNoProjeto(Projeto Projeto, string BaseUsada, string Pasta, string Aviso, Resultado<PlanoDeWorktree> Plano);

/// <summary>Nova worktree nos projetos marcados, com a mesma branch e uma pasta-mãe comum (um hotfix em vários repositórios).</summary>
public sealed class NovaWorktreeEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas,
    CriacaoDeWorktree criacao) : OperacaoEmLote<OpcoesDeWorktreeEmLote, WorktreeCriada>(projetos, dialogos, progresso)
{
    public override string Id => "git.worktree-lote";

    public override string Nome => Mensagens.Ler("WorktreeLoteNome");

    /// <summary>Um por repositório: worktree marcada conta como o seu principal.</summary>
    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeWorktreeEmLote opcoes) => Repositorios(base.ProjetosAlvo(opcoes));

    public static IReadOnlyList<Projeto> Repositorios(IReadOnlyList<Projeto> marcados) =>
    [
        .. marcados.Select(p => p.EhWorktree ? p with { Nome = Path.GetFileName(p.WorktreeDe), Caminho = p.WorktreeDe, WorktreeDe = "" } : p)
            .DistinctBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase),
    ];

    protected override Erro? Validar(OpcoesDeWorktreeEmLote opcoes, IReadOnlyList<Projeto> alvo) =>
        opcoes.Branch.Trim().Length == 0 ? new Erro(Mensagens.Ler("WorktreeInformeBranch"))
        : !Path.IsPathFullyQualified(opcoes.PastaMae.Trim()) ? new Erro(Mensagens.Ler("WorktreeCaminhoAbsoluto"))
        : base.Validar(opcoes, alvo);

    public async Task<PlanoNoProjeto> PlanejarAsync(Projeto projeto, OpcoesDeWorktreeEmLote opcoes, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        var branch = opcoes.Branch.Trim();
        var pasta = Path.Combine(opcoes.PastaMae.Trim(), CriacaoDeWorktree.NomeDaPasta(projeto.Nome));
        var copiar = opcoes.Copiar.GetValueOrDefault(repo) ?? [];
        if (await consultas.RefExisteAsync(repo, "refs/heads/" + branch, cancelar))
            return await Montar("", Mensagens.Formatar("WorktreeLoteBranchExiste", branch), new(repo, ModoDaWorktree.BranchExistente, branch, "", pasta));
        if (await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + branch, cancelar))
            return await Montar("origin/" + branch, Mensagens.Formatar("WorktreeLoteBranchRemota", branch), new(repo, ModoDaWorktree.BranchExistente, "origin/" + branch, "", pasta));

        var pedida = opcoes.Base.Trim();
        var usada = pedida.Length > 0 && await ExisteAsync(repo, pedida, cancelar) ? pedida : await BranchPadraoAsync(repo, cancelar);
        var aviso = pedida.Length > 0 && usada != pedida ? Mensagens.Formatar("WorktreeLoteSemBase", pedida, usada) : "";
        return await Montar(usada, aviso, new(repo, ModoDaWorktree.NovaBranch, branch, usada, pasta));

        async Task<PlanoNoProjeto> Montar(string baseUsada, string avisoDoProjeto, PedidoDeWorktree pedido) =>
            new(projeto, baseUsada, pasta, avisoDoProjeto, await criacao.PlanejarAsync(pedido with { Copiar = copiar }, cancelar));
    }

    protected override async Task<ResultadoDoProjeto<WorktreeCriada>> ExecutarEmProjeto(Projeto projeto, OpcoesDeWorktreeEmLote opcoes, CancellationToken cancelar)
    {
        var plano = await PlanejarAsync(projeto, opcoes, cancelar);
        if (!plano.Plano.EhOk) return ResultadoDoProjeto<WorktreeCriada>.Falha(plano.Plano.Erro);
        var criada = await criacao.CriarAsync(plano.Plano.Valor, cancelar);
        if (!criada.EhOk) return ResultadoDoProjeto<WorktreeCriada>.Falha(criada.Erro);
        var notas = new[] { plano.Aviso }.Concat(criada.Valor.Avisos).Where(t => t.Length > 0).ToArray();
        return notas.Length == 0
            ? ResultadoDoProjeto<WorktreeCriada>.Ok(criada.Valor, criada.Valor.Pasta)
            : ResultadoDoProjeto<WorktreeCriada>.Aviso($"{criada.Valor.Pasta}; {string.Join("; ", notas)}", criada.Valor);
    }

    async Task<bool> ExisteAsync(string repo, string revisao, CancellationToken cancelar) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options")
            .Argumento(revisao + "^{commit}"), cancelar)).Sucesso;

    /// <summary>A branch para onde o <c>origin/HEAD</c> aponta (<c>origin/main</c>); sem ele, a branch atual do principal.</summary>
    async Task<string> BranchPadraoAsync(string repo, CancellationToken cancelar)
    {
        var padrao = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("symbolic-ref").Opcao("--quiet").Opcao("--short").Argumento("refs/remotes/origin/HEAD"), cancelar);
        if (padrao.Sucesso && padrao.PrimeiraLinha().Trim() is { Length: > 0 } remota) return remota;
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        return atual.Length > 0 ? atual : "HEAD";
    }
}

/// <param name="Previas">Prévia de cada worktree (pelo caminho), congelada antes da confirmação: a execução recusa o que mudou desde ela.</param>
public sealed record OpcoesDeRemocaoEmLote(DestinoDasAlteracoes Destino = DestinoDasAlteracoes.Stash)
{
    public IReadOnlyDictionary<string, Resultado<PreviaDaRemocao>> Previas { get; init; } = new Dictionary<string, Resultado<PreviaDaRemocao>>();
}

/// <summary>Remover as worktrees marcadas (o fim de um hotfix em vários repositórios), com a mesma prévia de uma por uma.</summary>
public sealed class RemoverWorktreesEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, RemocaoDeWorktree remocao)
    : OperacaoEmLote<OpcoesDeRemocaoEmLote, WorktreeRemovida>(projetos, dialogos, progresso)
{
    public override string Id => "git.worktree-remover-lote";

    public override string Nome => Mensagens.Ler("WorktreeRemoverLoteNome");

    public override bool Destrutiva => true;

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeRemocaoEmLote opcoes) => [.. base.ProjetosAlvo(opcoes).Where(p => p.EhWorktree)];

    protected override Erro? Validar(OpcoesDeRemocaoEmLote opcoes, IReadOnlyList<Projeto> alvo) =>
        alvo.Count == 0 ? new Erro(Mensagens.Ler("WorktreeNenhumaMarcada"), null, Mensagens.Ler("WorktreeMarqueAsWorktrees")) : null;

    protected override async Task<OpcoesDeRemocaoEmLote> PrepararOpcoesAsync(OpcoesDeRemocaoEmLote opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var previas = new Dictionary<string, Resultado<PreviaDaRemocao>>(StringComparer.OrdinalIgnoreCase);
        foreach (var projeto in alvo) previas[projeto.Caminho] = await remocao.PreverAsync(projeto.WorktreeDe, projeto.Caminho, cancelar);
        return opcoes with { Previas = previas };
    }

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeRemocaoEmLote opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var linhas = alvo.Select(p => opcoes.Previas.GetValueOrDefault(p.Caminho) is { } previa
            ? $"{p.Nome}: {(previa.EhOk ? Descrever(previa.Valor) : previa.Erro.Causa)}" : p.Nome).ToList();
        var destino = Mensagens.Ler(opcoes.Destino == DestinoDasAlteracoes.Stash ? "WorktreeLoteGuardar" : "WorktreeLoteDescartar");
        return Task.FromResult<Previa?>(new Previa(Mensagens.Formatar("WorktreeRemoverLoteTitulo", Plural.De(alvo.Count, "Worktrees")), destino, linhas));
    }

    public static string Descrever(PreviaDaRemocao previa)
    {
        var partes = new List<string>();
        if (previa.Alterados > 0) partes.Add(Plural.De(previa.Alterados, "WorktreeAlterados"));
        if (previa.NaoVersionados > 0) partes.Add(Plural.De(previa.NaoVersionados, "WorktreeNaoVersionados"));
        if (previa.CommitsNaoEnviados > 0) partes.Add(Plural.De(previa.CommitsNaoEnviados, "WorktreeCommitsNaoEnviados"));
        if (previa.Operacao.Length > 0) partes.Add(Mensagens.Formatar("WorktreePelaMetade", previa.Operacao));
        if (previa.Worktree.Bloqueada) partes.Add(Mensagens.Ler("WorktreeBloqueadaCurto"));
        return partes.Count == 0 ? Mensagens.Ler("WorktreeLimpa") : string.Join(", ", partes);
    }

    protected override async Task<ResultadoDoProjeto<WorktreeRemovida>> ExecutarEmProjeto(Projeto projeto, OpcoesDeRemocaoEmLote opcoes, CancellationToken cancelar)
    {
        var previa = opcoes.Previas.GetValueOrDefault(projeto.Caminho) ?? await remocao.PreverAsync(projeto.WorktreeDe, projeto.Caminho, cancelar);
        if (!previa.EhOk) return ResultadoDoProjeto<WorktreeRemovida>.Falha(previa.Erro);
        var removida = await remocao.RemoverAsync(previa.Valor, new OpcoesDeRemocao(opcoes.Destino), cancelar);
        if (!removida.EhOk) return ResultadoDoProjeto<WorktreeRemovida>.Falha(removida.Erro);
        return ResultadoDoProjeto<WorktreeRemovida>.Ok(removida.Valor, removida.Valor.Stash.Length > 0
            ? Mensagens.Formatar("WorktreeRemovidaComStash", removida.Valor.Stash) : Mensagens.Ler("WorktreeRemovida"));
    }
}
