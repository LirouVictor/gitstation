namespace GitStation.Core.Repos;

/// <summary>Servidores (host) que um projeto contata pelos remotos; remoto em pasta local não tem servidor.</summary>
public static class ServidoresDoProjeto
{
    /// <param name="remoto">Só esse remoto; nulo para todos (fetch --all).</param>
    public static async Task<IReadOnlyList<string>> LerAsync(IGit git, string repo, string? remoto, CancellationToken cancelar)
    {
        var nome = remoto is null ? ".*" : System.Text.RegularExpressions.Regex.Escape(remoto);
        var args = Git.Em(repo).Comando("config").Opcao("--get-regexp").Argumento($@"^remote\.{nome}\.(push)?url$");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return [];
        return [.. saida.Linhas()
            .Select(l => l.Split(' ', 2) is [_, var url] ? Host(url.Trim()) : "")
            .Where(h => h.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Vazio para caminho local (C:\…, \\servidor\…, /c/…, file://).</summary>
    public static string Host(string url)
    {
        if (url.Length == 0 || url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return "";
        if (url.Length >= 2 && char.IsAsciiLetter(url[0]) && url[1] == ':') return "";
        if (url[0] is '/' or '\\' or '.') return "";
        return FalhasDoGit.HostDaUrl(url).ToLowerInvariant();
    }
}
