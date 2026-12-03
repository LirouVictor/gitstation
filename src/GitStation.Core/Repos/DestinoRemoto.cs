namespace GitStation.Core.Repos;

internal static class DestinoRemoto
{
    internal readonly record struct Destino(GitArgs Args, string Nome);

    public static async Task<Resultado<string>> LerUrlDePushAsync(IGit git, string repo, string remoto, CancellationToken cancelar)
    {
        var urls = await LerUrlsAsync(git, Git.Em(repo), remoto, push: true, cancelar);
        if (urls.Length == 0) return Resultado.Falha<string>($"o projeto não tem remote {remoto}");
        if (urls.Any(string.IsNullOrWhiteSpace)) return Resultado.Falha<string>($"o remote {remoto} tem um endereço de push vazio");
        return urls.Length == 1
            ? Resultado.Ok(urls[0])
            : Resultado.Falha<string>($"{remoto} tem mais de um endereço de push; use um remote com destino único");
    }

    public static async Task<Resultado<IReadOnlyDictionary<string, string>>> LerRefsAsync(
        IGit git, string repo, string remoto, string url, string? referencia, CancellationToken cancelar)
    {
        var destino = await FixarAsync(git, repo, remoto, url, push: false, cancelar);
        if (!destino.EhOk) return Resultado.Falha<IReadOnlyDictionary<string, string>>(destino.Erro);
        var nome = destino.Valor.Nome;
        var args = destino.Valor.Args.Comando("ls-remote").Opcao("--refs")
            .Caminhos(referencia is null ? [nome] : [nome, referencia]).ComTimeout(ConsultasGit.TempoLongo);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return Resultado.Falha<IReadOnlyDictionary<string, string>>($"não foi possível consultar o destino de push de {remoto}");
        var refs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var campos in saida.Linhas().Select(l => l.Split('\t')).Where(c => c.Length == 2)) refs[campos[1]] = campos[0];
        return Resultado.Ok<IReadOnlyDictionary<string, string>>(refs);
    }

    public static async Task<Resultado<Destino>> ComandoPushAsync(IGit git, string repo, string remoto, string url, CancellationToken cancelar)
    {
        var destino = await FixarAsync(git, repo, remoto, url, push: true, cancelar);
        return destino.Mapear(d => d with
        {
            Args = d.Args.Config($"remote.{d.Nome}.mirror", "false").Comando("push").Opcao("--no-follow-tags")
                .ComTimeout(ConsultasGit.TempoLongo),
        });
    }

    public static async Task<bool> BuscarRefAsync(IGit git, string repo, string remoto, string url, string referencia, CancellationToken cancelar)
    {
        var destino = await FixarAsync(git, repo, remoto, url, push: false, cancelar);
        if (!destino.EhOk) return false;
        var args = destino.Valor.Args.Comando("fetch").Opcao("--quiet").Opcao("--no-tags").Opcao("--no-write-fetch-head").Opcao("--refmap=")
            .Caminhos([destino.Valor.Nome, referencia]).ComTimeout(ConsultasGit.TempoLongo);
        return (await git.ExecutarBrutoAsync(args, cancelar)).Sucesso;
    }

    static async Task<Resultado<Destino>> FixarAsync(IGit git, string repo, string remoto, string url, bool push, CancellationToken cancelar)
    {
        var campo = push ? "pushurl" : "url";
        var chave = $"remote.{remoto}.{campo}";
        var args = Git.Em(repo).Config(chave, "").Config(chave, url);
        if (await LerUrlsAsync(git, args, remoto, push, cancelar) is [var efetiva] && efetiva == url)
            return Resultado.Ok(new Destino(args, remoto));

        // Git anterior ao 2.46 acrescenta o valor vazio à lista. Um nome só deste comando evita destinos extras.
        var outro = "gitstation-" + Guid.NewGuid().ToString("N");
        var config = await git.ExecutarAsync(Git.Em(repo).Comando("config").Opcao("--null").Opcao("--list"), cancelar);
        if (!config.EhOk) return Resultado.Falha<Destino>(config.Erro);
        var prefixo = $"remote.{remoto}.";
        args = Git.Em(repo).Config($"remote.{outro}.url", url);
        if (push) args = args.Config($"remote.{outro}.pushurl", url);
        foreach (var item in config.Valor.Texto.Split('\0'))
        {
            var partes = item.Split('\n', 2);
            if (!partes[0].StartsWith(prefixo, StringComparison.Ordinal)) continue;
            var opcao = partes[0][prefixo.Length..];
            if (opcao is not ("url" or "pushurl")) args = args.Config($"remote.{outro}.{opcao}", partes.Length == 2 ? partes[1] : "true");
        }
        // Git mais antigo exige que o nome esteja gravado no repositório para remote get-url.
        // ls-remote --get-url aceita o remote de -c, sem conectar, e aplica a mesma reescrita de URL do pushurl explícito.
        var confirmada = await git.ExecutarBrutoAsync(args.Comando("ls-remote").Opcao("--get-url").Caminhos([outro]), cancelar);
        cancelar.ThrowIfCancellationRequested();
        if (confirmada.Sucesso && confirmada.Texto.TrimEnd('\r', '\n') == url)
            return Resultado.Ok(new Destino(args, outro));
        return Resultado.Falha<Destino>($"não foi possível fixar o endereço de push de {remoto}");
    }

    static async Task<string[]> LerUrlsAsync(IGit git, GitArgs args, string remoto, bool push, CancellationToken cancelar)
    {
        args = args.Comando("remote").Argumento("get-url").Opcao("--all");
        if (push) args = args.Opcao("--push");
        var saida = await git.ExecutarBrutoAsync(args.Caminhos([remoto]), cancelar);
        cancelar.ThrowIfCancellationRequested();
        if (!saida.Sucesso || saida.Texto.Length == 0) return [];
        var texto = saida.Texto.Replace("\r\n", "\n", StringComparison.Ordinal);
        return (texto.EndsWith('\n') ? texto[..^1] : texto).Split('\n');
    }
}
