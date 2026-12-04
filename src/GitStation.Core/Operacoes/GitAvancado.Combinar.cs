using GitStation.Core.Diff;

namespace GitStation.Core.Operacoes;

public sealed record PreviaDeCombinacao(PlanoDoRebaseInterativo Plano, int Quantidade, string Mensagem, IReadOnlyList<string> Remotas)
{
    public RevisoesDoDiff Revisoes => new(Plano.Commits[Quantidade - 1].Hash, Plano.Base);
}

public sealed partial class GitAvancado
{
    /// <param name="selecionados">Hashes na ordem da grade, mais recente primeiro.</param>
    public async Task<Resultado<PreviaDeCombinacao>> PrepararCombinacaoAsync(string repo, IReadOnlyList<string> selecionados,
        CancellationToken ct = default)
    {
        if (selecionados.Count < 2)
            return Resultado.Falha<PreviaDeCombinacao>("Selecione pelo menos dois commits.");
        if (await ValidarRepositorioParaCombinarAsync(repo, ct) is { } erro)
            return Resultado.Falha<PreviaDeCombinacao>(erro);
        var plano = await PlanejarRebaseAsync(repo, selecionados[^1] + "^", ct);
        if (!plano.EhOk) return Resultado.Falha<PreviaDeCombinacao>(plano.Erro);
        var intervalo = plano.Valor.Commits.Take(selecionados.Count).Select(c => c.Hash);
        if (!intervalo.SequenceEqual(selecionados.Reverse(), StringComparer.Ordinal))
            return Resultado.Falha<PreviaDeCombinacao>("Selecione commits consecutivos no histórico da branch atual.");

        var remotas = await RemotasDaCombinacaoAsync(repo, selecionados[^1], ct);
        if (!remotas.EhOk) return Resultado.Falha<PreviaDeCombinacao>(remotas.Erro);
        var mensagens = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--reverse").Opcao("--format=%B%x00")
            .Argumento($"{plano.Valor.Base}..{selecionados[0]}"), ct);
        return mensagens.Mapear(m => new PreviaDeCombinacao(plano.Valor, selecionados.Count,
            string.Join("\n\n", m.Texto.Split('\0', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)), remotas.Valor));
    }

    public async Task<Resultado<SaidaProcesso>> CombinarCommitsAsync(string repo, PreviaDeCombinacao previa, string mensagem, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(mensagem) || mensagem.Contains('\0'))
            return Resultado.Falha<SaidaProcesso>("Informe uma mensagem de commit válida.");
        if (previa.Quantidade < 2 || previa.Quantidade > previa.Plano.Commits.Count)
            return Resultado.Falha<SaidaProcesso>("Revise o intervalo de commits a combinar.");
        if (await ValidarRepositorioParaCombinarAsync(repo, ct) is { } erro)
            return Resultado.Falha<SaidaProcesso>(erro);
        var plano = previa.Plano;
        var atual = await PlanejarRebaseAsync(repo, plano.Base, ct);
        if (!atual.EhOk) return Resultado.Falha<SaidaProcesso>(atual.Erro);
        if (atual.Valor.Head != plano.Head || atual.Valor.Branch != plano.Branch ||
            !atual.Valor.Commits.Select(c => c.Hash).SequenceEqual(plano.Commits.Select(c => c.Hash), StringComparer.Ordinal))
            return Resultado.Falha<SaidaProcesso>("A branch ou o commit atual mudou. Revise a combinação novamente.");
        var remotas = await RemotasDaCombinacaoAsync(repo, plano.Commits[0].Hash, ct);
        if (!remotas.EhOk) return Resultado.Falha<SaidaProcesso>(remotas.Erro);
        if (!remotas.Valor.SequenceEqual(previa.Remotas, StringComparer.Ordinal))
            return Resultado.Falha<SaidaProcesso>("As referências remotas mudaram. Revise a combinação novamente.");

        var backup = $"backup/combinar-{Guid.NewGuid():N}";
        var criado = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Argumento(backup).Argumento(plano.Head), ct);
        if (!criado.EhOk) return Resultado.Falha<SaidaProcesso>(criado.Erro);
        var instrucoes = plano.Commits.Select((c, i) => $"{AcaoDaCombinacao(i, previa.Quantidade)} {c.Hash}");
        var resultado = await RebaseInterativoAsync(repo, plano, string.Join('\n', instrucoes), mensagem.Trim(), ct);
        return resultado.EhOk ? resultado
            : Resultado.Falha<SaidaProcesso>(resultado.Erro with
            {
                AcaoSugerida = $"Se o rebase ficou em andamento, aborte-o antes de tentar novamente com a mensagem revisada. Backup: {backup}.",
            });
    }

    static string AcaoDaCombinacao(int indice, int quantidade) => indice switch
    {
        _ when indice == 0 || indice >= quantidade => "pick",
        _ when indice == quantidade - 1 => "squash",
        _ => "fixup",
    };

    async Task<Erro?> ValidarRepositorioParaCombinarAsync(string repo, CancellationToken ct)
    {
        if (await BisectAtivoAsync(repo, ct) || await consultas.OperacaoEmAndamentoAsync(repo, ct) is { Length: > 0 })
            return new("Conclua a operação em andamento antes de combinar commits.");
        var status = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain=v1")
            .Opcao("--untracked-files=all").Opcao("--ignore-submodules=none"), ct);
        if (!status.EhOk) return status.Erro;
        return status.Valor.Texto.Length > 0 ? new("Guarde ou faça commit das alterações locais antes de combinar commits.") : null;
    }

    async Task<Resultado<IReadOnlyList<string>>> RemotasDaCombinacaoAsync(string repo, string primeiro, CancellationToken ct)
    {
        var remotas = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--contains", primeiro)
            .Opcao("--format=%(refname:short)%09%(symref)").Argumento("refs/remotes"), ct);
        return remotas.Mapear<IReadOnlyList<string>>(r => [.. r.Linhas().Select(l => l.Split('\t'))
            .Where(p => p.Length == 1 || p[1].Length == 0).Select(p => p[0])]);
    }
}
