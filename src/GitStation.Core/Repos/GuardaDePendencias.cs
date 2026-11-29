namespace GitStation.Core.Repos;

/// <summary>Guarda as pendências em stash antes de uma operação e devolve no final (rebase e sync).</summary>
public sealed class GuardaDePendencias(IGit git, ConsultasGit consultas)
{
    /// <summary>Hash do stash criado, ou nulo se não havia pendências.</summary>
    public async Task<Resultado<string?>> GuardarAsync(string repo, string mensagem, CancellationToken cancelar = default)
    {
        var pendencias = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain").Opcao("-uall"), cancelar);
        if (!pendencias.EhOk) return Resultado.Falha<string?>(pendencias.Erro);
        if (pendencias.Valor.Saida.Length == 0) return Resultado.Ok<string?>(null);

        var marcador = $"{mensagem} [{Guid.NewGuid():N}]";
        var args = Git.Em(repo).Comando("stash").Argumento("push").Opcao("--include-untracked").Opcao("-m", marcador);
        var push = await git.ExecutarAsync(args, cancelar);
        if (!push.EhOk) return Resultado.Falha<string?>(push.Erro);

        var lista = await ListarAsync(repo, CancellationToken.None);
        if (!lista.EhOk) return Resultado.Falha<string?>(lista.Erro);
        var entradas = lista.Valor.FindAll(e => e.Mensagem == marcador);
        return entradas.Count != 1
            ? Resultado.Falha<string?>("Não foi possível identificar o stash criado.", acao: "Confira as alterações e a lista de stashes.")
            : Resultado.Ok<string?>(entradas[0].Hash);
    }

    /// <summary>Devolve o índice e as alterações locais do stash certo, mesmo se surgiu outro no topo da lista.</summary>
    public async Task<RestauracaoDePendencias> DevolverAsync(string repo, string hash)
    {
        if ((await consultas.OperacaoEmAndamentoAsync(repo)).Length > 0) return RestauracaoDePendencias.NaoAplicado;
        var apply = await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("apply").Opcao("--index").Argumento("--end-of-options").Argumento(hash));
        if (!apply.EhOk) return RestauracaoDePendencias.NaoAplicado;

        var lista = await ListarAsync(repo, CancellationToken.None);
        if (!lista.EhOk) return RestauracaoDePendencias.AplicadoMantido;
        var entradas = lista.Valor.FindAll(e => e.Hash == hash);
        if (entradas.Count == 0) return RestauracaoDePendencias.AplicadoERemovido;
        if (entradas.Count != 1) return RestauracaoDePendencias.AplicadoMantido;

        var seletor = entradas[0].Seletor;
        var atual = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options").Argumento(seletor));
        if (!atual.EhOk || atual.Valor.PrimeiraLinha() != hash) return RestauracaoDePendencias.AplicadoMantido;
        var drop = await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("drop").Argumento(seletor));
        return drop.EhOk ? RestauracaoDePendencias.AplicadoERemovido : RestauracaoDePendencias.AplicadoMantido;
    }

    internal async Task<Resultado<List<StashGuardado>>> ListarAsync(string repo, CancellationToken cancelar)
    {
        var lista = await git.ExecutarAsync(Git.Em(repo).Comando("stash").Argumento("list").Opcao("--format=%gd%x09%H%x09%gs"), cancelar);
        return lista.Mapear(s => s.Linhas().Select(l => l.Split('\t', 3))
            .Where(p => p.Length == 3).Select(p => new StashGuardado(p[0], p[1], MensagemDoStash(p[2]))).ToList());
    }

    static string MensagemDoStash(string assunto)
    {
        // O reflog prefixa mensagens criadas por stash push -m com a branch.
        var separador = assunto.IndexOf(": ", StringComparison.Ordinal);
        return separador >= 0 ? assunto[(separador + 2)..] : assunto;
    }
}

internal sealed record StashGuardado(string Seletor, string Hash, string Mensagem);

public enum RestauracaoDePendencias { NaoAplicado, AplicadoMantido, AplicadoERemovido }
