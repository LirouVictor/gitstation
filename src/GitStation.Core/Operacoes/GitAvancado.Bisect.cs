using System.Globalization;

namespace GitStation.Core.Operacoes;

public sealed record EstadoDoBisect(string Hash, string Assunto, int? Candidatos, string? PrimeiroRuim);

public sealed partial class GitAvancado
{
    public async Task<Resultado<EstadoDoBisect?>> LerBisectAsync(string repo, CancellationToken ct = default)
    {
        if (!await BisectAtivoAsync(repo, ct)) return Resultado.Ok<EstadoDoBisect?>(null);
        var head = await explorador.ResolverAsync(repo, "HEAD");
        if (!head.EhOk) return Resultado.Falha<EstadoDoBisect?>(head.Erro);
        var refs = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(refname:strip=2) %(objectname)")
            .Argumento("refs/bisect/"), ct);
        if (!refs.EhOk) return Resultado.Falha<EstadoDoBisect?>(refs.Erro);
        var linhas = refs.Valor.Linhas();
        var ruim = linhas.FirstOrDefault(l => l.StartsWith("bad ", StringComparison.Ordinal))?[4..];
        var boas = linhas.Where(l => l.StartsWith("good-", StringComparison.Ordinal)).Select(l => l[(l.IndexOf(' ') + 1)..]).ToArray();
        var total = ruim is null || boas.Length == 0 ? null : await ContarCandidatosAsync(repo, ruim, boas, ct);
        var primeiroRuim = total == 1 ? ruim : null;
        var assunto = await git.ExecutarAsync(Git.Em(repo).Comando("show").Opcao("-s").Opcao("--format=%s")
            .Argumento(primeiroRuim ?? head.Valor).Opcao("--"), ct);
        return assunto.Mapear<EstadoDoBisect?>(s => new(head.Valor, s.Texto.Trim(), total, primeiroRuim));
    }

    async Task<int?> ContarCandidatosAsync(string repo, string ruim, IReadOnlyList<string> boas, CancellationToken ct)
    {
        var args = Git.Em(repo).Comando("rev-list").Opcao("--count").Argumento(ruim).Opcao("--not");
        foreach (var boa in boas) args = args.Argumento(boa);
        var resultado = await git.ExecutarAsync(args.Opcao("--"), ct);
        return resultado.EhOk && int.TryParse(resultado.Valor.Texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var total)
            ? total : null;
    }
}
