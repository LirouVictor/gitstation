namespace GitStation.Core.Operacoes.Checkout;

/// <param name="Branch">Branch cujas pendências foram guardadas; nula se nada foi guardado.</param>
/// <param name="Nota">O que dizer no resumo; nula se não há o que dizer.</param>
/// <param name="Falhou">Vira aviso no resumo.</param>
public sealed record PassoDeAutoStash(string? Branch, string? Nota, bool Falhou = false, string? Hash = null);

/// <summary>
/// Ao sair de uma branch com pendências, guarda tudo (inclusive arquivos novos) num stash marcado
/// <c>GM-AUTO|branch|data</c>; ao voltar para ela, restaura. Em conflito o stash fica guardado.
/// </summary>
public sealed class AutoStash(IGit git, ConsultasGit consultas)
{
    const string Marca = "GM-AUTO";
    readonly GuardaDePendencias _guarda = new(git, consultas);

    public async Task<PassoDeAutoStash> GuardarAsync(string repo, string destino, CancellationToken cancelar = default)
    {
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        if (atual.Length == 0 || atual == destino) return new(null, null);
        if ((await consultas.OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0) return new(null, null);
        var mensagem = $"{Marca}|{atual}|{DateTime.Now:yyyyMMdd-HHmmss}";
        var push = await _guarda.GuardarAsync(repo, mensagem, cancelar);
        if (!push.EhOk) return new(null, "auto-stash falhou: " + push.Erro.Causa, Falhou: true);
        return push.Valor is { } hash
            ? new(atual, $"pendências de \"{atual}\" guardadas (auto-stash); voltam no checkout de \"{atual}\"", Hash: hash)
            : new(null, null);
    }

    public async Task<PassoDeAutoStash> RestaurarAsync(string repo, string branch, string? hash = null)
    {
        if (await consultas.BranchAtualAsync(repo) != branch)
            return new(null, $"auto-stash de \"{branch}\" mantido. A branch atual mudou.", Falhou: true);

        if (hash is null)
        {
            var lista = await _guarda.ListarAsync(repo, CancellationToken.None);
            if (!lista.EhOk) return new(null, "Não foi possível consultar os stashes.", Falhou: true);
            var prefixo = $"{Marca}|{branch}|";
            hash = lista.Valor.Find(e => e.Mensagem.StartsWith(prefixo, StringComparison.Ordinal))?.Hash;
            if (hash is null) return new(null, null);
        }

        return await _guarda.DevolverAsync(repo, hash) switch
        {
            RestauracaoDePendencias.AplicadoERemovido => new(null, $"pendências guardadas de \"{branch}\" foram restauradas"),
            RestauracaoDePendencias.AplicadoMantido => new(null,
                $"pendências de \"{branch}\" foram restauradas. A entrada ainda está na lista de stashes.", Falhou: true),
            _ => new(null, $"auto-stash de \"{branch}\" não restaurado. Confira os conflitos e a lista de stashes.", Falhou: true),
        };
    }
}
