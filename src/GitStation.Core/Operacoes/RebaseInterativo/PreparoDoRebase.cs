using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes.RebaseInterativo;

/// <param name="Mensagens">Mensagem completa de cada commit, pelo hash.</param>
/// <param name="Remotas">Branches remotas que já têm algum dos commits: reescrever pede push forçado depois.</param>
public sealed record PreviaDoRebase(PlanoDoRebaseInterativo Plano, IReadOnlyList<CommitResumido> Commits,
    IReadOnlyDictionary<string, string> Mensagens, IReadOnlyList<string> Remotas)
{
    public IReadOnlyList<PassoDoPlano> PassosIniciais => [.. Plano.Commits.Select(c => new PassoDoPlano(AcaoDoPasso.Pick, c.Hash))];

    public bool ExigePushForcado => Remotas.Count > 0;
}

/// <summary>Lê o que a tela do rebase precisa: commits com autor e data, mensagens completas e onde eles já foram enviados.</summary>
public sealed class PreparoDoRebase(IGit git, GitAvancado avancado)
{
    public async Task<Resultado<PreviaDoRebase>> PrepararAsync(string repo, string baseDoRebase, CancellationToken ct = default)
    {
        var plano = await avancado.PlanejarRebaseAsync(repo, baseDoRebase, ct);
        if (!plano.EhOk) return Resultado.Falha<PreviaDoRebase>(plano.Erro);
        var detalhes = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--reverse").Opcao("--topo-order")
            .Opcao("--date=format:%d/%m/%Y %H:%M").Opcao("--format=%H%x1f%an%x1f%ad%x1f%B%x00")
            .Argumento($"{plano.Valor.Base}..{plano.Valor.Head}"), ct);
        if (!detalhes.EhOk) return Resultado.Falha<PreviaDoRebase>(detalhes.Erro);
        var porHash = detalhes.Valor.Texto.Split('\0')
            .Select(b => b.TrimStart('\n', '\r').Split('\x1f', 4)).Where(p => p.Length == 4)
            .ToDictionary(p => p[0], StringComparer.Ordinal);
        var commits = plano.Valor.Commits.Select(c => porHash.TryGetValue(c.Hash, out var d) ? c with { Autor = d[1], Data = d[2] } : c).ToArray();
        var mensagens = commits.ToDictionary(c => c.Hash, c => porHash.TryGetValue(c.Hash, out var d) ? d[3].Trim() : c.Assunto,
            StringComparer.Ordinal);
        var remotas = await avancado.RemotasDaCombinacaoAsync(repo, plano.Valor.Commits[0].Hash, ct);
        if (!remotas.EhOk) return Resultado.Falha<PreviaDoRebase>(remotas.Erro);
        return Resultado.Ok(new PreviaDoRebase(plano.Valor with { Commits = commits }, commits, mensagens, remotas.Valor));
    }
}
