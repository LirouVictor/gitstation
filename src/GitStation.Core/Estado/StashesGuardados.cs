using System.Globalization;

namespace GitStation.Core.Estado;

/// <summary>Stashes guardados num projeto: quantos e quando foi feito o mais antigo.</summary>
public sealed record StashesDoProjeto(int Quantidade, DateTimeOffset MaisAntigo);

/// <summary>
/// Lê o reflog do stash (<c>logs/refs/stash</c>) direto da pasta .git, sem processo git: cada linha é uma entrada da pilha,
/// e a primeira é a mais antiga. O <c>git stash drop</c> e o <c>pop</c> reescrevem esse arquivo, então ele acompanha a pilha.
/// Em worktree, o stash é do repositório principal (<c>commondir</c>).
/// </summary>
public static class StashesGuardados
{
    public static StashesDoProjeto? Ler(string repo)
    {
        if (OperacaoEmAndamento.PastaGit(repo) is not { } git) return null;
        try
        {
            var reflog = Path.Combine(PastaComum(git), "logs", "refs", "stash");
            return File.Exists(reflog) ? Interpretar(File.ReadLines(reflog)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Linhas do reflog: "antigo novo Autor &lt;email&gt; 1700000000 -0300\tmensagem".</summary>
    public static StashesDoProjeto? Interpretar(IEnumerable<string> linhas)
    {
        var (quantidade, maisAntigo) = (0, DateTimeOffset.MaxValue);
        foreach (var linha in linhas)
        {
            if (linha.Length == 0) continue;
            quantidade++;
            if (Data(linha) is { } data && data < maisAntigo) maisAntigo = data;
        }

        return quantidade == 0 ? null : new(quantidade, maisAntigo == DateTimeOffset.MaxValue ? DateTimeOffset.MinValue : maisAntigo);
    }

    static DateTimeOffset? Data(string linha)
    {
        var fimDoEmail = linha.IndexOf('>', StringComparison.Ordinal);
        var tab = linha.IndexOf('\t', StringComparison.Ordinal);
        if (fimDoEmail < 0) return null;
        var partes = linha[(fimDoEmail + 1)..(tab > fimDoEmail ? tab : linha.Length)].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length > 0 && long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var segundos)
            ? DateTimeOffset.FromUnixTimeSeconds(segundos) : null;
    }

    internal static string PastaComum(string git)
    {
        var arquivo = Path.Combine(git, "commondir");
        return File.Exists(arquivo) ? Path.GetFullPath(File.ReadAllText(arquivo).Trim(), git) : git;
    }
}
