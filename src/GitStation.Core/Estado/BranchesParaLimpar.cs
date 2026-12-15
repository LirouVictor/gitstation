using System.Globalization;
using System.Text.RegularExpressions;

namespace GitStation.Core.Estado;

/// <summary>Branches locais que sobraram: upstream apagado no remoto e backups do próprio app mais velhos que o prazo.</summary>
public sealed record BranchesSobrando(int UpstreamSumiu, int BackupsAntigos)
{
    public int Total => UpstreamSumiu + BackupsAntigos;
}

/// <summary>
/// Conta, direto da pasta .git e sem processo git, o que a Limpeza de branches com os critérios "upstream sumiu" e "backup antigo"
/// listaria. É só o aviso da lateral: a prévia da limpeza relê tudo pelo git antes de apagar qualquer coisa. Repositório em
/// reftable (sem refs em arquivo) não é contado.
/// </summary>
public static partial class BranchesParaLimpar
{
    public const string PrefixoDoBackup = "backup/";

    /// <summary>Backup com menos dias que isto ainda é recente (pode ser o desfazer de algo de ontem).</summary>
    public const int DiasDoBackup = 30;

    public static BranchesSobrando? Contar(string repo, DateTimeOffset agora, Func<string, bool>? protegida = null)
    {
        if (OperacaoEmAndamento.PastaGit(repo) is not { } git) return null;
        try
        {
            var comum = StashesGuardados.PastaComum(git);
            if (Directory.Exists(Path.Combine(comum, "reftable"))) return null;
            var refs = LerRefs(comum);
            var atual = BranchAtual(git);
            var locais = refs.Where(r => r.StartsWith("refs/heads/", StringComparison.Ordinal)).Select(r => r[11..])
                .Where(n => n != atual && protegida?.Invoke(n) != true).ToList();
            var upstreams = LerUpstreams(Path.Combine(comum, "config"));
            var sumiu = locais.Count(n => upstreams.TryGetValue(n, out var u) && !refs.Contains(u));
            var backups = locais.Count(n => BackupAntigo(n, agora));
            return new(sumiu, backups);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Backup do app (<c>backup/…-AAAAMMDD-HHMMSS…</c>) feito há <see cref="DiasDoBackup"/> dias ou mais.</summary>
    public static bool BackupAntigo(string branch, DateTimeOffset agora) =>
        DataDoBackup(branch) is { } data && (agora.LocalDateTime - data).TotalDays >= DiasDoBackup;

    /// <summary>A data que o app pôs no nome do backup; nulo se não é backup ou não tem data.</summary>
    public static DateTime? DataDoBackup(string branch)
    {
        if (!branch.StartsWith(PrefixoDoBackup, StringComparison.Ordinal)) return null;
        var achado = DataNoNome().Match(branch);
        return achado.Success && DateTime.TryParseExact(achado.Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data : null;
    }

    /// <summary>branch → ref de rastreamento esperada (<c>refs/remotes/origin/x</c>), pelas seções <c>[branch "x"]</c> do config.</summary>
    internal static Dictionary<string, string> InterpretarUpstreams(IEnumerable<string> config)
    {
        var (resultado, remotos, merges) = (new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal));
        string? secao = null;
        foreach (var bruta in config)
        {
            var linha = bruta.Trim();
            if (linha.StartsWith('['))
            {
                var achado = SecaoDeBranch().Match(linha);
                secao = achado.Success ? achado.Groups[1].Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal) : null;
                continue;
            }
            if (secao is null) continue;
            var igual = linha.IndexOf('=', StringComparison.Ordinal);
            if (igual < 0) continue;
            var (chave, valor) = (linha[..igual].Trim(), linha[(igual + 1)..].Trim().Trim('"'));
            if (chave.Equals("remote", StringComparison.OrdinalIgnoreCase)) remotos[secao] = valor;
            else if (chave.Equals("merge", StringComparison.OrdinalIgnoreCase)) merges[secao] = valor;
        }

        foreach (var (branch, remoto) in remotos)
            if (remoto != "." && merges.TryGetValue(branch, out var merge) && merge.StartsWith("refs/heads/", StringComparison.Ordinal))
                resultado[branch] = $"refs/remotes/{remoto}/{merge[11..]}";
        return resultado;
    }

    static Dictionary<string, string> LerUpstreams(string config) =>
        File.Exists(config) ? InterpretarUpstreams(File.ReadLines(config)) : new(StringComparer.Ordinal);

    /// <summary>Refs em arquivo (refs/heads, refs/remotes) mais as do packed-refs.</summary>
    static HashSet<string> LerRefs(string comum)
    {
        var refs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pasta in new[] { "refs/heads", "refs/remotes" })
        {
            var raiz = Path.Combine(comum, pasta);
            if (!Directory.Exists(raiz)) continue;
            foreach (var arquivo in Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories))
                refs.Add(Path.GetRelativePath(comum, arquivo).Replace('\\', '/'));
        }

        var empacotadas = Path.Combine(comum, "packed-refs");
        if (File.Exists(empacotadas))
            foreach (var linha in File.ReadLines(empacotadas))
                if (linha.Length > 0 && linha[0] is not ('#' or '^') && linha.IndexOf(' ', StringComparison.Ordinal) is > 0 and var espaco)
                    refs.Add(linha[(espaco + 1)..].Trim());
        return refs;
    }

    static string BranchAtual(string git)
    {
        var head = Path.Combine(git, "HEAD");
        var linha = File.Exists(head) ? File.ReadLines(head).FirstOrDefault() ?? "" : "";
        return linha.StartsWith("ref: refs/heads/", StringComparison.Ordinal) ? linha[16..].Trim() : "";
    }

    [GeneratedRegex(@"^\[\s*branch\s+""((?:[^""\\]|\\.)*)""\s*\]", RegexOptions.CultureInvariant)]
    private static partial Regex SecaoDeBranch();

    [GeneratedRegex(@"\d{8}-\d{6}", RegexOptions.CultureInvariant)]
    private static partial Regex DataNoNome();
}
