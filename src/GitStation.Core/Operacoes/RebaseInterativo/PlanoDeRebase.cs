namespace GitStation.Core.Operacoes.RebaseInterativo;

public enum AcaoDoPasso { Pick, Reword, Edit, Squash, Fixup, Drop, Exec, Break }

/// <summary>Uma linha do plano. Passo de commit tem <see cref="Hash"/>; Exec tem <see cref="Comando"/>; Break não tem nada.</summary>
public sealed record PassoDoPlano(AcaoDoPasso Acao, string Hash = "", string Comando = "")
{
    public bool EhCommit => Acao is not (AcaoDoPasso.Exec or AcaoDoPasso.Break);

    public bool Combina => Acao is AcaoDoPasso.Squash or AcaoDoPasso.Fixup;
}

/// <param name="Hash">Commit que abre o grupo (pick, reword ou edit).</param>
/// <param name="Juntos">Squash e fixup que entram nele, na ordem.</param>
/// <param name="MensagemEditavel">Reword ou grupo com squash: a mensagem final pode ser escrita antes de começar.</param>
public sealed record CommitFinal(string Hash, IReadOnlyList<PassoDoPlano> Juntos, string Mensagem, bool MensagemEditavel, bool MensagemMudou,
    bool ParaParaEditar);

/// <summary>Como a branch fica depois do plano: os commits finais, na ordem, e os descartados.</summary>
public sealed record ResultadoDoPlano(IReadOnlyList<CommitFinal> Commits, IReadOnlyList<string> Descartados);

public static class PlanoDeRebase
{
    static readonly string[] PrefixosDeFixup = ["fixup! ", "amend! "];
    const string PrefixoDeSquash = "squash! ";

    /// <summary>
    /// Cada commit esperado aparece uma vez, o primeiro commit mantido não é squash/fixup e todo exec tem comando.
    /// <paramref name="deFora"/> são commits de outra branch ou tag que o usuário pôs no plano: entram como os outros, mas
    /// podem sair dele sem drop.
    /// </summary>
    public static Erro? Validar(IReadOnlyList<PassoDoPlano> passos, IEnumerable<string> esperados, IEnumerable<string>? deFora = null)
    {
        var faltando = esperados.ToHashSet(StringComparer.Ordinal);
        var permitidos = (deFora ?? []).ToHashSet(StringComparer.Ordinal);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var passo in passos)
        {
            if (passo.Acao == AcaoDoPasso.Exec && string.IsNullOrWhiteSpace(passo.Comando)) return new(Mensagens.Ler("PlanoExecSemComando"));
            if (!passo.EhCommit) continue;
            if (!vistos.Add(passo.Hash)) return new(Mensagens.Formatar("PlanoCommitRepetido", Curto(passo.Hash)));
            if (!faltando.Remove(passo.Hash) && !permitidos.Contains(passo.Hash))
                return new(Mensagens.Formatar("PlanoCommitDesconhecido", Curto(passo.Hash)));
        }
        if (faltando.Count > 0) return new(Mensagens.Formatar("PlanoCommitFaltando", Curto(faltando.First())));
        var primeiro = passos.FirstOrDefault(p => p.EhCommit && p.Acao != AcaoDoPasso.Drop);
        if (primeiro is null) return new(Mensagens.Ler("PlanoTudoDescartado"));
        return primeiro.Combina ? new(Mensagens.Ler("PlanoComecaComSquash")) : null;
    }

    /// <param name="originais">Mensagem completa de cada commit.</param>
    /// <param name="editadas">Mensagem final escrita pelo usuário, pela chave do commit que abre o grupo.</param>
    public static ResultadoDoPlano Montar(IReadOnlyList<PassoDoPlano> passos, IReadOnlyDictionary<string, string> originais,
        IReadOnlyDictionary<string, string> editadas)
    {
        var grupos = new List<(PassoDoPlano Abre, List<PassoDoPlano> Juntos)>();
        var descartados = new List<string>();
        foreach (var passo in passos.Where(p => p.EhCommit))
        {
            if (passo.Acao == AcaoDoPasso.Drop) descartados.Add(passo.Hash);
            else if (passo.Combina && grupos.Count > 0) grupos[^1].Juntos.Add(passo);
            else grupos.Add((passo, []));
        }
        return new([.. grupos.Select(g => Final(g.Abre, g.Juntos, originais, editadas))], descartados);
    }

    static CommitFinal Final(PassoDoPlano abre, List<PassoDoPlano> juntos, IReadOnlyDictionary<string, string> originais,
        IReadOnlyDictionary<string, string> editadas)
    {
        var original = originais.GetValueOrDefault(abre.Hash, "").Trim();
        var editavel = abre.Acao == AcaoDoPasso.Reword || juntos.Any(j => j.Acao == AcaoDoPasso.Squash);
        var padrao = string.Join("\n\n", new[] { original }.Concat(juntos.Where(j => j.Acao == AcaoDoPasso.Squash)
            .Select(j => originais.GetValueOrDefault(j.Hash, "").Trim())).Where(m => m.Length > 0));
        var mensagem = editavel && editadas.TryGetValue(abre.Hash, out var escrita) && escrita.Trim().Length > 0 ? escrita.Trim() : padrao;
        return new(abre.Hash, juntos, mensagem, editavel, !string.Equals(mensagem, original, StringComparison.Ordinal),
            abre.Acao == AcaoDoPasso.Edit);
    }

    /// <summary>
    /// Leva cada "fixup! X", "amend! X" e "squash! X" para logo depois do commit X (pelo assunto ou pelo começo do hash),
    /// como o <c>--autosquash</c> do git. Commits sem alvo anterior ficam onde estão.
    /// </summary>
    public static IReadOnlyList<PassoDoPlano> Autosquash(IReadOnlyList<PassoDoPlano> passos, Func<string, string> assunto)
    {
        var resultado = passos.ToList();
        foreach (var passo in passos.Where(p => p.EhCommit && p.Acao != AcaoDoPasso.Drop))
        {
            if (Marcado(assunto(passo.Hash)) is not { } marca) continue;
            var indice = resultado.IndexOf(passo);
            var alvo = resultado.Take(indice).ToList().FindIndex(p => p.EhCommit && Corresponde(p, marca.Alvo, assunto));
            if (alvo < 0) continue;
            resultado.RemoveAt(indice);
            var destino = alvo + 1;
            while (destino < resultado.Count && resultado[destino].Combina) destino++;
            resultado.Insert(destino, passo with { Acao = marca.Acao });
        }
        return resultado;
    }

    public static bool TemMarcaDeAutosquash(string assunto) => Marcado(assunto) is not null;

    static (AcaoDoPasso Acao, string Alvo)? Marcado(string assunto)
    {
        if (assunto.StartsWith(PrefixoDeSquash, StringComparison.Ordinal)) return (AcaoDoPasso.Squash, Alvo(assunto[PrefixoDeSquash.Length..]));
        var prefixo = PrefixosDeFixup.FirstOrDefault(p => assunto.StartsWith(p, StringComparison.Ordinal));
        return prefixo is null ? null : (AcaoDoPasso.Fixup, Alvo(assunto[prefixo.Length..]));
    }

    // "fixup! fixup! X" aponta para X, como no git.
    static string Alvo(string resto)
    {
        var alvo = resto.Trim();
        while (Marcado(alvo) is { } interno) alvo = interno.Alvo;
        return alvo;
    }

    static bool Corresponde(PassoDoPlano passo, string alvo, Func<string, string> assunto) =>
        string.Equals(assunto(passo.Hash), alvo, StringComparison.Ordinal)
        || (alvo.Length >= 4 && alvo.All(Uri.IsHexDigit) && passo.Hash.StartsWith(alvo, StringComparison.OrdinalIgnoreCase));

    internal static string Curto(string hash) => hash.Length > 9 ? hash[..9] : hash;
}
