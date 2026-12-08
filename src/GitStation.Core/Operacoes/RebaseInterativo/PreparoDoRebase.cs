using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes.RebaseInterativo;

/// <param name="Commits">Commits do plano e os de fora (outra branch ou tag) que o usuário pôs nele.</param>
/// <param name="Mensagens">Mensagem completa de cada commit, pelo hash.</param>
/// <param name="Remotas">Branches remotas que já têm algum dos commits: reescrever pede push forçado depois.</param>
public sealed record PreviaDoRebase(PlanoDoRebaseInterativo Plano, IReadOnlyList<CommitResumido> Commits,
    IReadOnlyDictionary<string, string> Mensagens, IReadOnlyList<string> Remotas)
{
    public IReadOnlyList<PassoDoPlano> PassosIniciais => [.. Plano.Commits.Select(c => new PassoDoPlano(AcaoDoPasso.Pick, c.Hash))];

    public bool ExigePushForcado => Remotas.Count > 0;

    /// <summary>Commits que não são da branch: entram como pick e podem sair do plano sem drop.</summary>
    public IReadOnlyList<string> HashesDeFora => [.. Commits.Select(c => c.Hash).Except(Plano.Commits.Select(c => c.Hash), StringComparer.Ordinal)];

    public bool EhDeFora(string hash) => !Plano.Commits.Any(c => c.Hash == hash) && Commits.Any(c => c.Hash == hash);

    public PreviaDoRebase ComCommitDeFora(CommitDeFora deFora)
    {
        if (Commits.Any(c => c.Hash == deFora.Commit.Hash)) return this;
        var mensagens = new Dictionary<string, string>(Mensagens, StringComparer.Ordinal) { [deFora.Commit.Hash] = deFora.Mensagem };
        return this with { Commits = [.. Commits, deFora.Commit], Mensagens = mensagens };
    }
}

/// <summary>Commit de outra branch ou tag para entrar no plano como pick (o git o aplica como um cherry-pick).</summary>
public sealed record CommitDeFora(CommitResumido Commit, string Mensagem);

/// <summary>Lê o que a tela do rebase precisa: commits com autor e data, mensagens completas e onde eles já foram enviados.</summary>
public sealed class PreparoDoRebase(IGit git, GitAvancado avancado)
{
    const string FormatoDoCommit = "--format=%H%x1f%an%x1f%ad%x1f%B%x00";
    const string FormatoDaData = "--date=format:%d/%m/%Y %H:%M";

    public async Task<Resultado<PreviaDoRebase>> PrepararAsync(string repo, string baseDoRebase, CancellationToken ct = default)
    {
        var plano = await avancado.PlanejarRebaseAsync(repo, baseDoRebase, ct);
        if (!plano.EhOk) return Resultado.Falha<PreviaDoRebase>(plano.Erro);
        var detalhes = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--reverse").Opcao("--topo-order")
            .Opcao(FormatoDaData).Opcao(FormatoDoCommit).Argumento($"{plano.Valor.Base}..{plano.Valor.Head}"), ct);
        if (!detalhes.EhOk) return Resultado.Falha<PreviaDoRebase>(detalhes.Erro);
        var porHash = Detalhes(detalhes.Valor.Texto);
        var commits = plano.Valor.Commits.Select(c => porHash.TryGetValue(c.Hash, out var d) ? c with { Autor = d[1], Data = d[2] } : c).ToArray();
        var mensagens = commits.ToDictionary(c => c.Hash, c => porHash.TryGetValue(c.Hash, out var d) ? d[3].Trim() : c.Assunto,
            StringComparer.Ordinal);
        var remotas = await avancado.RemotasDaCombinacaoAsync(repo, plano.Valor.Commits[0].Hash, ct);
        if (!remotas.EhOk) return Resultado.Falha<PreviaDoRebase>(remotas.Erro);
        return Resultado.Ok(new PreviaDoRebase(plano.Valor with { Commits = commits }, commits, mensagens, remotas.Valor));
    }

    /// <summary>
    /// Hash (inteiro ou começo), branch ou tag de um commit para entrar no plano. Recusa merge (o rebase interativo não
    /// aplica merge como pick) e commit que já está na branch (viraria um commit vazio).
    /// </summary>
    public async Task<Resultado<CommitDeFora>> ResolverCommitAsync(string repo, PlanoDoRebaseInterativo plano, string referencia,
        CancellationToken ct = default)
    {
        var resolvido = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet")
            .Opcao("--end-of-options").Argumento(referencia + "^{commit}"), ct);
        var hash = resolvido.Sucesso ? resolvido.PrimeiraLinha() : "";
        if (hash.Length == 0) return Resultado.Falha<CommitDeFora>(Mensagens.Formatar("PlanoCommitDesconhecido", referencia));
        if ((await git.ExecutarBrutoAsync(Git.Em(repo).Comando("merge-base").Opcao("--is-ancestor").Argumento(hash).Argumento(plano.Head), ct)).Sucesso)
            return Resultado.Falha<CommitDeFora>(Mensagens.Formatar("PlanoCommitJaNaBranch", referencia));
        var log = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao(FormatoDaData)
            .Opcao("--format=%H%x1f%h%x1f%P%x1f%an%x1f%ad%x1f%B").Argumento(hash).Opcao("--"), ct);
        if (!log.EhOk) return Resultado.Falha<CommitDeFora>(log.Erro);
        var partes = log.Valor.Texto.TrimStart('\n', '\r').Split('\x1f', 6);
        if (partes.Length < 6) return Resultado.Falha<CommitDeFora>(Mensagens.Formatar("PlanoCommitDesconhecido", referencia));
        if (partes[2].Trim().Contains(' ')) return Resultado.Falha<CommitDeFora>(Mensagens.Formatar("PlanoCommitDeMerge", referencia));
        var mensagem = partes[5].Trim();
        var origem = referencia.All(Uri.IsHexDigit) ? "" : referencia;
        return Resultado.Ok(new CommitDeFora(new CommitResumido(partes[0], partes[1], partes[4], partes[3], mensagem.Split('\n', 2)[0].Trim(), origem),
            mensagem));
    }

    /// <summary>
    /// Sugestões do "Inserir commit…": os commits mais recentes das outras branches (locais e remotas) e tags que a branch
    /// não tem, com a referência por onde cada um foi achado em <see cref="CommitResumido.Origem"/>.
    /// </summary>
    public async Task<IReadOnlyList<CommitResumido>> CommitsDeForaAsync(string repo, PlanoDoRebaseInterativo plano, int limite = 60,
        CancellationToken ct = default)
    {
        var log = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--no-merges").Opcao("--date-order").Opcao("--source")
            .Opcao($"--max-count={limite}").Opcao("--format=%H%x1f%h%x1f%S%x1f%s")
            .Opcao("--branches").Opcao("--tags").Opcao("--remotes").Opcao("--not").Argumento(plano.Head).Opcao("--"), ct);
        if (!log.EhOk) return [];
        return [.. log.Valor.Linhas().Select(l => l.Split('\x1f', 4)).Where(p => p.Length == 4)
            .Select(p => new CommitResumido(p[0], p[1], "", "", p[3], NomeCurto(p[2])))];
    }

    static string NomeCurto(string referencia)
    {
        foreach (var prefixo in new[] { "refs/heads/", "refs/remotes/", "refs/tags/" })
            if (referencia.StartsWith(prefixo, StringComparison.Ordinal)) return referencia[prefixo.Length..];
        return referencia;
    }

    static Dictionary<string, string[]> Detalhes(string texto) =>
        texto.Split('\0').Select(b => b.TrimStart('\n', '\r').Split('\x1f', 4)).Where(p => p.Length == 4)
            .ToDictionary(p => p[0], StringComparer.Ordinal);
}
