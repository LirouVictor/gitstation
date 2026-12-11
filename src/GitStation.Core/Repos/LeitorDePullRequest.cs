using System.Text.Json;
using System.Text.RegularExpressions;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Processos;

namespace GitStation.Core.Repos;

public enum ChecksDoPullRequest { SemChecks, Aprovados, Pendentes, Falharam }

public sealed record PullRequest(int Numero, Uri Url, bool Rascunho, ChecksDoPullRequest Checks, string? Revisao);

public sealed record ConsultaDePullRequest(PullRequest? PullRequest = null, bool Indisponivel = false);

/// <summary>Consulta somente PRs abertos da branch rastreada no GitHub usando a autenticação do GitHub CLI.</summary>
public sealed partial class LeitorDePullRequest(IGit git, IProcessoRunner processos)
{
    static readonly Dictionary<string, string?> Ambiente = new() { ["GH_PROMPT_DISABLED"] = "1", ["GH_NO_UPDATE_NOTIFIER"] = "1" };
    const string Campos = "number,url,isDraft,isCrossRepository,reviewDecision,statusCheckRollup";
    const string PrefixoDaBranch = "refs/heads/";

    public async Task<ConsultaDePullRequest> LerAsync(string pasta, string branch, CancellationToken cancelar)
    {
        var referencia = PrefixoDaBranch + branch;
        var refs = await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("for-each-ref")
            .Opcao("--format=%(refname)%00%(upstream:remotename)%00%(upstream:remoteref)").Caminhos([referencia]), cancelar);
        var dados = refs.Texto.Split('\n').Select(l => l.TrimEnd('\r').Split('\0'))
            .FirstOrDefault(p => p is [var nome, { Length: > 0 }, var remota] && nome == referencia && remota.StartsWith(PrefixoDaBranch, StringComparison.Ordinal));
        if (!refs.Sucesso || dados is null) return new();

        var url = await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("remote").Argumento("get-url").Caminhos([dados[1]]), cancelar);
        var repositorio = url.Sucesso ? RepositorioGithub(url.PrimeiraLinha()) : null;
        if (repositorio is null) return new();

        var saida = await processos.ExecutarAsync(new("gh.exe",
            ["pr", "list", "--repo", $"github.com/{repositorio}", $"--head={dados[2][PrefixoDaBranch.Length..]}", "--state=open", "--json", Campos],
            Ambiente: Ambiente, Timeout: TimeSpan.FromSeconds(12)), cancelar);
        if (!saida.Sucesso) return new(Indisponivel: true);
        try { return new(Interpretar(saida.Texto, repositorio)); }
        catch (JsonException) { return new(Indisponivel: true); }
    }

    internal static string? RepositorioGithub(string url)
    {
        var normalizada = CopiaDosMarcados.NormalizarUrl(url);
        var match = EnderecoGithub().Match(normalizada);
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static PullRequest? Interpretar(string json, string repositorio)
    {
        using var documento = JsonDocument.Parse(json);
        if (documento.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException();
        foreach (var pr in documento.RootElement.EnumerateArray())
        {
            if (pr.ValueKind != JsonValueKind.Object || pr.TryGetProperty("isCrossRepository", out var fork) && fork.ValueKind == JsonValueKind.True) continue;
            if (!pr.TryGetProperty("number", out var numero) || numero.ValueKind != JsonValueKind.Number || !numero.TryGetInt32(out var id) || id <= 0) continue;
            var endereco = new Uri($"https://github.com/{repositorio}/pull/{id}");
            if (!string.Equals(Texto(pr, "url"), endereco.AbsoluteUri, StringComparison.OrdinalIgnoreCase)) continue;
            return new(id, endereco, pr.TryGetProperty("isDraft", out var rascunho) && rascunho.ValueKind == JsonValueKind.True,
                Checks(pr), Texto(pr, "reviewDecision"));
        }
        return null;
    }

    static ChecksDoPullRequest Checks(JsonElement pr)
    {
        if (!pr.TryGetProperty("statusCheckRollup", out var checks) || checks.ValueKind != JsonValueKind.Array || checks.GetArrayLength() == 0)
            return ChecksDoPullRequest.SemChecks;
        var pendente = false;
        foreach (var check in checks.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.Object))
        {
            var estado = Texto(check, "conclusion") ?? Texto(check, "state");
            if (estado is "FAILURE" or "ERROR" or "CANCELLED" or "TIMED_OUT" or "ACTION_REQUIRED" or "STARTUP_FAILURE" or "STALE")
                return ChecksDoPullRequest.Falharam;
            if (estado is not ("SUCCESS" or "NEUTRAL" or "SKIPPED")) pendente = true;
        }
        return pendente ? ChecksDoPullRequest.Pendentes : ChecksDoPullRequest.Aprovados;
    }

    static string? Texto(JsonElement elemento, string nome) =>
        elemento.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    [GeneratedRegex(@"^https://github\.com/([a-z0-9_.-]+/[a-z0-9_.-]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnderecoGithub();
}
