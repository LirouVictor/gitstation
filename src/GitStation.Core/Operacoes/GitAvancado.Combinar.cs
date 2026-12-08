using System.Globalization;
using System.Text;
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
            return Resultado.Falha<PreviaDeCombinacao>(Mensagens.Ler("CombinarDoisCommits"));
        var plano = await PlanejarRebaseAsync(repo, selecionados[^1] + "^", ct);
        if (!plano.EhOk) return Resultado.Falha<PreviaDeCombinacao>(plano.Erro);
        if (await ValidarRepositorioAsync(repo, plano.Valor, rebase: false, ct) is { } erro)
            return Resultado.Falha<PreviaDeCombinacao>(erro);
        var intervalo = plano.Valor.Commits.Take(selecionados.Count).Select(c => c.Hash);
        if (!intervalo.SequenceEqual(selecionados.Reverse(), StringComparer.Ordinal))
            return Resultado.Falha<PreviaDeCombinacao>(Mensagens.Ler("CombinarConsecutivos"));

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
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("CombinarMensagemInvalida"));
        if (previa.Quantidade < 2 || previa.Quantidade > previa.Plano.Commits.Count)
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("CombinarReviseIntervalo"));
        var plano = previa.Plano;
        if (await ValidarRepositorioAsync(repo, plano, rebase: false, ct) is { } erro)
            return Resultado.Falha<SaidaProcesso>(erro);
        var atual = await PlanejarRebaseAsync(repo, plano.Base, ct);
        if (!atual.EhOk) return Resultado.Falha<SaidaProcesso>(atual.Erro);
        if (atual.Valor.Head != plano.Head || atual.Valor.Branch != plano.Branch ||
            !atual.Valor.Commits.Select(c => c.Hash).SequenceEqual(plano.Commits.Select(c => c.Hash), StringComparer.Ordinal))
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("CombinarBranchMudou"));
        var remotas = await RemotasDaCombinacaoAsync(repo, plano.Commits[0].Hash, ct);
        if (!remotas.EhOk) return Resultado.Falha<SaidaProcesso>(remotas.Erro);
        if (!remotas.Valor.SequenceEqual(previa.Remotas, StringComparer.Ordinal))
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("CombinarRemotasMudaram"));

        var backup = await CriarBackupAsync(repo, plano, "combinar", ct);
        if (!backup.EhOk) return Resultado.Falha<SaidaProcesso>(backup.Erro);
        var instrucoes = plano.Commits.Select((c, i) => $"{AcaoDaCombinacao(i, previa.Quantidade)} {c.Hash}");
        var resultado = await RebaseInterativoAsync(repo, plano, string.Join('\n', instrucoes), mensagem.Trim(), ct);
        // O backup fica para desfazer a combinação; a Saída informa o nome para o usuário apagar quando não precisar mais.
        return resultado.EhOk
            ? Resultado.Ok(resultado.Valor with
            {
                Saida = Encoding.UTF8.GetBytes(Mensagens.Formatar("CombinarFeito", backup.Valor) + $"\n{resultado.Valor.Texto}"),
            })
            : Resultado.Falha<SaidaProcesso>(resultado.Erro with
            {
                AcaoSugerida = Mensagens.Formatar("CombinarSeORebase", backup.Valor),
            });
    }

    static string AcaoDaCombinacao(int indice, int quantidade) => indice switch
    {
        _ when indice == 0 || indice >= quantidade => "pick",
        _ when indice == quantidade - 1 => "squash",
        _ => "fixup",
    };

    /// <summary>Mesmo padrão dos backups da exclusão de branches: backup/&lt;branch&gt;-&lt;data&gt;, com sufixo se já existir.</summary>
    internal async Task<Resultado<string>> CriarBackupAsync(string repo, PlanoDoRebaseInterativo plano, string rotulo, CancellationToken ct)
    {
        var nomeBase = $"backup/{plano.Branch.Replace('/', '-')}-{rotulo}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        for (var tentativa = 1; tentativa <= 20; tentativa++)
        {
            var nome = tentativa == 1 ? nomeBase : $"{nomeBase}-{tentativa}";
            if (await consultas.RefVerificaAsync(repo, "refs/heads/" + nome, ct)) continue;
            var criado = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Argumento(nome).Argumento(plano.Head), ct);
            return criado.EhOk ? Resultado.Ok(nome) : Resultado.Falha<string>(criado.Erro);
        }
        return Resultado.Falha<string>(Mensagens.Ler("CombinarSemNomeBackup"));
    }

    /// <summary>
    /// Arquivos rastreados precisam estar limpos. Não rastreados só bloqueiam quando algum commit do intervalo mexe no mesmo
    /// caminho, porque o rebase pararia no meio ao tentar sobrescrevê-los.
    /// </summary>
    internal async Task<Erro?> ValidarRepositorioAsync(string repo, PlanoDoRebaseInterativo plano, bool rebase, CancellationToken ct)
    {
        if (await BisectAtivoAsync(repo, ct) || await consultas.OperacaoEmAndamentoAsync(repo, ct) is { Length: > 0 })
            return new(Mensagens.Ler(rebase ? "InterativoConclua" : "CombinarConcluaAntes"));
        var status = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain=v1")
            .Opcao("--untracked-files=no").Opcao("--ignore-submodules=none"), ct);
        if (!status.EhOk) return status.Erro;
        if (status.Valor.Texto.Length > 0) return new(Mensagens.Ler(rebase ? "RebaseGuardeAntes" : "CombinarGuardeAntes"));

        var soltos = await git.ExecutarAsync(Git.Em(repo).Comando("ls-files").Opcao("--others").Opcao("--exclude-standard").Opcao("-z"), ct);
        if (!soltos.EhOk) return soltos.Erro;
        var naoRastreados = soltos.Valor.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (naoRastreados.Length == 0) return null;
        var tocados = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--format=").Opcao("--name-only").Opcao("-z")
            .Opcao("--no-renames").Argumento($"{plano.Base}..{plano.Head}").Opcao("--"), ct);
        if (!tocados.EhOk) return tocados.Erro;
        var caminhos = tocados.Valor.Texto.Split(['\0', '\n'], StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var conflitantes = naoRastreados.Where(caminhos.Contains).Take(5).ToArray();
        return conflitantes.Length == 0 ? null
            : new(Mensagens.Formatar(rebase ? "RebaseSobrescritos" : "CombinarSobrescritos", string.Join(", ", conflitantes)));
    }

    internal async Task<Resultado<IReadOnlyList<string>>> RemotasDaCombinacaoAsync(string repo, string primeiro, CancellationToken ct)
    {
        var remotas = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--contains", primeiro)
            .Opcao("--format=%(refname:short)%09%(symref)").Argumento("refs/remotes"), ct);
        return remotas.Mapear<IReadOnlyList<string>>(r => [.. r.Linhas().Select(l => l.Split('\t'))
            .Where(p => p.Length == 1 || p[1].Length == 0).Select(p => p[0])]);
    }
}
