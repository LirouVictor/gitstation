using GitStation.Core.Historico;

namespace GitStation.Core.Diff;

public sealed record OrigensDoConflito(IReadOnlyList<BlocoDeBlame> Atual, IReadOnlyList<BlocoDeBlame> Entrando)
{
    public IReadOnlyList<BlocoDeBlame> Base { get; init; } = [];
    public CommitDoBlame? Recebido { get; init; }
}

public sealed partial class ServicoConflito
{
    /// <summary>Blame opcional dos lados de leitura. O resultado editável não tem uma revisão própria.</summary>
    public async Task<OrigensDoConflito> LerOrigensAsync(string repo, ArquivoEmConflito arquivo, CancellationToken cancelar = default)
    {
        if (arquivo.Estado is not { } estado) return new([], []);
        var ids = EstagiosDoConflito.DoIndice(estado.Indice);
        var hashEntrando = LeitorDoEstadoDoConflito.CommitDe(estado, arquivo.Lados.RevisaoEntrando);
        var atual = LerOrigemAsync(repo, arquivo.Caminho, LeitorDoEstadoDoConflito.CommitDe(estado, arquivo.Lados.RevisaoAtual), ids[1], cancelar);
        var entrando = LerOrigemAsync(repo, arquivo.Caminho, hashEntrando, ids[2], cancelar);
        var cherryPick = arquivo.Lados.Operacao == "cherry-pick" && hashEntrando is not null;
        var origem = LerOrigemAsync(repo, arquivo.Caminho, cherryPick ? hashEntrando + "^" : null, ids[0], cancelar);
        await Task.WhenAll(atual, entrando, origem);
        var blocosEntrando = await entrando;
        var recebido = cherryPick ? await LerRecebidoAsync(repo, arquivo.Caminho, hashEntrando!, blocosEntrando, cancelar) : null;
        return new(await atual, blocosEntrando) { Base = await origem, Recebido = recebido };
    }

    async Task<IReadOnlyList<BlocoDeBlame>> LerOrigemAsync(string repo, string caminho, string? commit, string? blob, CancellationToken cancelar)
    {
        if (commit is null || blob is null) return [];
        // A numeração do blame só vale se a revisão contém exatamente o blob mostrado neste estágio.
        var resolver = Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options").Argumento($"{commit}:{caminho}");
        var objeto = await git.ExecutarBrutoAsync(resolver, cancelar);
        if (!objeto.Sucesso || !string.Equals(blob, objeto.Texto.Trim(), StringComparison.OrdinalIgnoreCase)) return [];
        var blocos = await new ExploradorGit(git).LerBlocosDeBlameAsync(repo, commit, caminho, cancelar);
        return blocos.ValorOu([]);
    }

    async Task<CommitDoBlame?> LerRecebidoAsync(string repo, string caminho, string hash, IReadOnlyList<BlocoDeBlame> blocos, CancellationToken cancelar)
    {
        if (blocos.FirstOrDefault(b => b.Commit.Hash == hash) is { } bloco) return bloco.Commit;
        var log = Git.Em(repo).Comando("log").Opcao("-1").Opcao("--format=%an%x00%s").Opcao("--end-of-options").Argumento(hash);
        var saida = await git.ExecutarBrutoAsync(log, cancelar);
        var campos = saida.Sucesso ? saida.Texto.TrimEnd('\r', '\n').Split('\0', 2) : [];
        return campos.Length == 2 ? new(hash, campos[0], "", DateTimeOffset.UnixEpoch, campos[1], caminho) : null;
    }
}
