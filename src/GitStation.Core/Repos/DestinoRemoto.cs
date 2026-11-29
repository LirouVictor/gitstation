namespace GitStation.Core.Repos;

internal static class DestinoRemoto
{
    public static async Task<Resultado<string>> LerUrlDePushAsync(IGit git, string repo, string remoto, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("remote").Argumento("get-url").Opcao("--push").Opcao("--all").Caminhos([remoto]);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        var urls = saida.Linhas().ToArray();
        if (!saida.Sucesso || urls.Length == 0) return Resultado.Falha<string>($"o projeto não tem remote {remoto}");
        return urls.Length == 1
            ? Resultado.Ok(urls[0])
            : Resultado.Falha<string>($"{remoto} tem mais de um endereço de push; use um remote com destino único");
    }

    public static async Task<Resultado<IReadOnlyDictionary<string, string>>> LerRefsAsync(
        IGit git, string repo, string remoto, string url, string? referencia, CancellationToken cancelar)
    {
        var args = FixarUrl(repo, remoto, "url", url).Comando("ls-remote").Opcao("--refs")
            .Caminhos(referencia is null ? [remoto] : [remoto, referencia]).ComTimeout(ConsultasGit.TempoLongo);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return Resultado.Falha<IReadOnlyDictionary<string, string>>($"não foi possível consultar o destino de push de {remoto}");
        var refs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var campos in saida.Linhas().Select(l => l.Split('\t')).Where(c => c.Length == 2)) refs[campos[1]] = campos[0];
        return Resultado.Ok<IReadOnlyDictionary<string, string>>(refs);
    }

    public static GitArgs ComandoPush(string repo, string remoto, string url) =>
        FixarUrl(repo, remoto, "pushurl", url).Config($"remote.{remoto}.mirror", "false").Comando("push").Opcao("--no-follow-tags")
            .ComTimeout(ConsultasGit.TempoLongo);

    public static GitArgs BuscarRef(string repo, string remoto, string url, string referencia) =>
        FixarUrl(repo, remoto, "url", url).Comando("fetch").Opcao("--quiet").Opcao("--no-tags").Opcao("--no-write-fetch-head").Opcao("--refmap=")
            .Caminhos([remoto, referencia]).ComTimeout(ConsultasGit.TempoLongo);

    // No Git, um valor vazio limpa a lista de URLs só deste comando. O remote mantém seu nome para hooks e upstream.
    static GitArgs FixarUrl(string repo, string remoto, string campo, string url)
    {
        var chave = $"remote.{remoto}.{campo}";
        return Git.Em(repo).Config(chave, "").Config(chave, url);
    }
}
