using System.Text;

namespace GitStation.Core.Historico;

/// <summary>Referências e worktrees que determinam o alcance e as decorações de uma consulta.</summary>
public sealed record RevisaoDoHistorico(string Repositorio, string Escopo, bool Merges, string Referencias, string Worktrees);

/// <summary>Posição na ordem do Git para uma revisão específica.</summary>
public sealed class ContinuacaoDoHistorico
{
    internal ContinuacaoDoHistorico(RevisaoDoHistorico revisao, IReadOnlyList<CommitLinha> pendentes, IReadOnlyList<string>? ordem = null,
        int posicao = 0)
    {
        (Revisao, Pendentes, Ordem, Posicao) = (revisao, pendentes, ordem, posicao);
    }

    public RevisaoDoHistorico Revisao { get; }
    internal IReadOnlyList<CommitLinha> Pendentes { get; }
    internal IReadOnlyList<string>? Ordem { get; }
    internal int Posicao { get; }

    internal ContinuacaoDoHistorico NaRevisao(RevisaoDoHistorico revisao) => new(revisao, Pendentes, Ordem, Posicao);

    public bool TemPaginaNoBuffer(int tamanho) => Ordem is { } ordem && (Pendentes.Count >= tamanho || Posicao == ordem.Count);
}

public sealed record PaginaDoHistorico(RevisaoDoHistorico Revisao, IReadOnlyList<CommitLinha> Commits,
    ContinuacaoDoHistorico? Continuacao, bool Reiniciou);

public sealed partial class LeitorDeHistorico
{
    const int PaginasPorLote = 4;
    bool _gitSemRefsRaiz;

    public async Task<Resultado<RevisaoDoHistorico>> FotografarAsync(string repo, string escopo, bool merges,
        CancellationToken cancelar)
    {
        // --all inclui pontas destacadas de worktrees vinculadas, além do HEAD desta pasta.
        var listarWorktrees = string.IsNullOrWhiteSpace(escopo) || Volatile.Read(ref _gitSemRefsRaiz);
        var tarefasRefs = LerRefsDaPaginaAsync(repo, cancelar);
        var tarefasWorktrees = listarWorktrees ? LerHeadsDasWorktreesAsync(repo, cancelar) : null;
        if (tarefasWorktrees is not null) await Task.WhenAll(tarefasRefs, tarefasWorktrees);
        var refs = await tarefasRefs;
        if (!refs.EhOk) return Resultado.Falha<RevisaoDoHistorico>(refs.Erro);
        var incluiHead = refs.Valor.StartsWith("HEAD\0", StringComparison.Ordinal) || refs.Valor.Contains("\nHEAD\0", StringComparison.Ordinal);
        if (incluiHead && tarefasWorktrees is null) return Resultado.Ok(new RevisaoDoHistorico(repo, escopo, merges, refs.Valor, ""));
        var heads = await (tarefasWorktrees ?? LerHeadsDasWorktreesAsync(repo, cancelar));
        return heads.Mapear(worktrees => new RevisaoDoHistorico(repo, escopo, merges, refs.Valor, worktrees));
    }

    async Task<Resultado<string>> LerRefsDaPaginaAsync(string repo, CancellationToken cancelar)
    {
        // O log decora com todas as refs, mesmo quando a travessia começa numa única branch.
        var args = Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(refname)%00%(objectname)%00%(symref)");
        if (!Volatile.Read(ref _gitSemRefsRaiz))
        {
            var refs = await git.ExecutarAsync(args.Opcao("--include-root-refs"), cancelar);
            if (refs.EhOk || refs.Erro.Explicacao is not { } detalhe || !detalhe.Contains("unknown option `include-root-refs'", StringComparison.Ordinal))
                return refs.Mapear(s => s.Texto);
            Volatile.Write(ref _gitSemRefsRaiz, true);
        }
        return (await git.ExecutarAsync(args, cancelar)).Mapear(s => s.Texto);
    }

    async Task<Resultado<string>> LerHeadsDasWorktreesAsync(string repo, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("worktree").Opcao("list").Opcao("--porcelain").Opcao("-z");
        return (await git.ExecutarAsync(args, cancelar)).Mapear(s => s.Texto);
    }

    /// <summary>
    /// Fotografa as refs e lê a página. O processo da leitura nasce junto com a foto, mas só resolve refs depois que ela termina:
    /// se lesse antes, uma ref que mudasse no meio deixaria uma leitura velha com a revisão nova, e a conferência final não veria.
    /// </summary>
    public async Task<Resultado<PaginaDoHistorico>> FotografarELerPaginaAsync(string repo, string escopo, bool merges, int tamanho,
        IReadOnlyList<CommitLinha> anteriores, ContinuacaoDoHistorico? continuacao, CancellationToken cancelar)
    {
        using var descartar = CancellationTokenSource.CreateLinkedTokenSource(cancelar);
        var foto = FotografarAsync(repo, escopo, merges, cancelar);
        var prevista = continuacao?.Revisao ?? new RevisaoDoHistorico(repo, escopo, merges, "", "");
        var leitura = LerPaginaAsync(prevista, tamanho, anteriores, continuacao, foto, descartar.Token);
        try
        {
            var lida = await foto;
            if (!lida.EhOk) return Resultado.Falha<PaginaDoHistorico>(lida.Erro);
            var revisao = lida.Valor;
            if (continuacao is not null && revisao != prevista)
            {
                await descartar.CancelAsync();
                return await LerPrimeiraPaginaAsync(revisao, tamanho, null, cancelar);
            }
            return (await leitura).Mapear(p => p with { Revisao = revisao, Continuacao = p.Continuacao?.NaRevisao(revisao) });
        }
        finally
        {
            // Com foto que falhou ou revisão nova, o processo da leitura não pode sobrar.
            await descartar.CancelAsync();
            await ((Task)leitura).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public Task<Resultado<PaginaDoHistorico>> LerPaginaAsync(RevisaoDoHistorico revisao, int tamanho,
        IReadOnlyList<CommitLinha> anteriores, ContinuacaoDoHistorico? continuacao, CancellationToken cancelar) =>
        LerPaginaAsync(revisao, tamanho, anteriores, continuacao, foto: null, cancelar);

    async Task<Resultado<PaginaDoHistorico>> LerPaginaAsync(RevisaoDoHistorico revisao, int tamanho,
        IReadOnlyList<CommitLinha> anteriores, ContinuacaoDoHistorico? continuacao, Task? foto, CancellationToken cancelar)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tamanho);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tamanho, int.MaxValue / PaginasPorLote);
        if (continuacao?.Revisao != revisao) return await LerPrimeiraPaginaAsync(revisao, tamanho, foto, cancelar);

        var ordem = continuacao.Ordem;
        if (ordem is null)
        {
            var lida = await LerOrdemAsync(revisao, foto, cancelar);
            foto = null;
            if (!lida.EhOk) return Resultado.Falha<PaginaDoHistorico>(lida.Erro);
            ordem = lida.Valor;
            if (ordem.Count <= anteriores.Count || ordem[anteriores.Count] != continuacao.Pendentes[0].Hash
                || !ordem.Take(anteriores.Count).SequenceEqual(anteriores.Select(c => c.Hash)))
                return await LerPrimeiraPaginaAsync(revisao, tamanho, null, cancelar);
        }

        var posicao = continuacao.Posicao;
        var pendentes = continuacao.Pendentes;
        if (continuacao.TemPaginaNoBuffer(tamanho))
            return Resultado.Ok(SepararPagina(revisao, tamanho, pendentes, ordem, posicao));

        var hashes = ordem.Skip(posicao).Take(tamanho * PaginasPorLote - pendentes.Count).ToArray();
        var lidos = await LerHashesDaPaginaAsync(revisao.Repositorio, hashes, foto, cancelar);
        if (!lidos.EhOk) return Resultado.Falha<PaginaDoHistorico>(lidos.Erro);
        return Resultado.Ok(SepararPagina(revisao, tamanho, [.. pendentes, .. lidos.Valor], ordem, posicao + hashes.Length));
    }

    static PaginaDoHistorico SepararPagina(RevisaoDoHistorico revisao, int tamanho, IReadOnlyList<CommitLinha> lidos,
        IReadOnlyList<string> ordem, int posicao)
    {
        var proxima = lidos.Count > tamanho || posicao < ordem.Count
            ? new ContinuacaoDoHistorico(revisao, lidos.Skip(tamanho).ToArray(), ordem, posicao)
            : null;
        return new(revisao, lidos.Count > tamanho ? lidos.Take(tamanho).ToArray() : lidos, proxima, Reiniciou: false);
    }

    async Task<Resultado<PaginaDoHistorico>> LerPrimeiraPaginaAsync(RevisaoDoHistorico revisao, int tamanho, Task? foto,
        CancellationToken cancelar)
    {
        var lidos = await LerAsync(revisao.Repositorio, revisao.Escopo, revisao.Merges, tamanho + 1, foto, cancelar);
        if (!lidos.EhOk) return Resultado.Falha<PaginaDoHistorico>(lidos.Erro);
        var continuacao = lidos.Valor.Count > tamanho
            ? new ContinuacaoDoHistorico(revisao, [lidos.Valor[tamanho]], posicao: tamanho + 1)
            : null;
        var commits = continuacao is null ? lidos.Valor : lidos.Valor.Take(tamanho).ToArray();
        return Resultado.Ok(new PaginaDoHistorico(revisao, commits, continuacao, Reiniciou: true));
    }

    async Task<Resultado<IReadOnlyList<string>>> LerOrdemAsync(RevisaoDoHistorico revisao, Task? foto, CancellationToken cancelar)
    {
        var todas = string.IsNullOrWhiteSpace(revisao.Escopo);
        var args = Ordenar(Git.Em(revisao.Repositorio).Comando("rev-list"), todas, revisao.Merges);
        var lida = await git.ExecutarAsync(SelecionarEscopo(args, revisao.Escopo, todas, foto).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return lida.Mapear<IReadOnlyList<string>>(s => s.Linhas());
    }

    async Task<Resultado<IReadOnlyList<CommitLinha>>> LerHashesDaPaginaAsync(string repo, string[] hashes, Task? foto,
        CancellationToken cancelar)
    {
        if (hashes.Length == 0) return Resultado.Ok<IReadOnlyList<CommitLinha>>([]);
        // O runner usa UTF-8 na entrada. A repetição com --ignore-missing protege o primeiro hash do BOM.
        var entrada = Encoding.ASCII.GetBytes(hashes[0] + "\n" + string.Join('\n', hashes) + "\n");
        var args = Git.Em(repo).Comando("log").Opcao("--no-walk=unsorted").Opcao("--ignore-missing")
            .Opcao("--stdin").Opcao(FormatoDaLinha).ComEntrada(entrada);
        if (foto is not null) args = args.ComEntradaDepoisDe(foto);
        var lidos = await LerLinhasAsync(args, cancelar);
        if (lidos.EhOk && !lidos.Valor.Select(c => c.Hash).SequenceEqual(hashes))
            return Resultado.Falha<IReadOnlyList<CommitLinha>>(Mensagens.Ler("HistoricoPaginaIncompleta"));
        return lidos;
    }
}
