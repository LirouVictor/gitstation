using System.Globalization;
using GitStation.Core.Estado;

namespace GitStation.Core.Worktrees;

/// <param name="Situacao">Código de uma letra do <c>git status --porcelain</c> (M, A, D, R, U ou ? para não versionado).</param>
/// <param name="Adicionadas">Linhas a mais pelo <c>diff --numstat HEAD</c>; nulo em binário ou não versionado.</param>
public sealed record ArquivoDaWorktree(string Situacao, string Caminho, int? Adicionadas = null, int? Removidas = null);

/// <param name="Estado">Branch, alterações, rastreamento e operação pela metade da pasta; nulo se a pasta não existe.</param>
/// <param name="CriadaAPartirDe">"main · 12/12/2026 14:03", pelo primeiro registro do reflog da branch; vazio sem reflog.</param>
public sealed record DetalheDaWorktree(WorktreeGit Worktree, EstadoDoProjeto? Estado, UltimoCommit? UltimoCommit, string CriadaAPartirDe,
    IReadOnlyList<ArquivoDaWorktree> Arquivos)
{
    public bool PastaExiste => Estado is not null;
}

/// <summary>Leitura rica das worktrees de um repositório para a janela Worktrees: a lista do git e a situação de cada pasta.</summary>
public sealed class LeitorDeWorktrees(IGit git, GitAvancado avancado, LeitorDeEstado estados)
{
    readonly LeitorDeUltimoCommit _commits = new(git);
    const int MaximoDeArquivos = 500;

    public Task<Resultado<IReadOnlyList<WorktreeGit>>> ListarAsync(string repo, CancellationToken cancelar = default) =>
        avancado.WorktreesAsync(repo, cancelar);

    /// <summary>Situação de cada pasta da lista (em paralelo), na mesma ordem.</summary>
    public async Task<IReadOnlyList<EstadoDoProjeto?>> EstadosAsync(IReadOnlyList<WorktreeGit> worktrees, CancellationToken cancelar = default)
    {
        var lidos = new EstadoDoProjeto?[worktrees.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, worktrees.Count), new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = cancelar },
            async (i, ct) => lidos[i] = await EstadoAsync(worktrees[i], ct));
        return lidos;
    }

    public async Task<DetalheDaWorktree> DetalharAsync(WorktreeGit worktree, CancellationToken cancelar = default)
    {
        var estado = await EstadoAsync(worktree, cancelar);
        if (estado is null) return new(worktree, null, null, "", []);
        var commit = await _commits.LerAsync(worktree.Caminho, cancelar);
        var origem = worktree.Principal || worktree.Branch.Length == 0 ? "" : await CriadaAPartirDeAsync(worktree.Caminho, worktree.Branch, cancelar);
        return new(worktree, estado, commit, origem, await ArquivosAsync(worktree.Caminho, cancelar));
    }

    async Task<EstadoDoProjeto?> EstadoAsync(WorktreeGit worktree, CancellationToken cancelar)
    {
        if (worktree.Prunavel || !ConsultasGit.EhRepositorio(worktree.Caminho)) return null;
        var estado = await estados.LerAsync(new Projeto(worktree.Nome, worktree.Caminho), cancelar);
        return estado.Falha.Length > 0 ? null : estado;
    }

    /// <summary>Arquivos alterados e não versionados da pasta, com as linhas a mais e a menos dos versionados.</summary>
    public async Task<IReadOnlyList<ArquivoDaWorktree>> ArquivosAsync(string pasta, CancellationToken cancelar = default)
    {
        var status = await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("status").Opcao("--porcelain").Opcao("-z").Opcao("--untracked-files=all"), cancelar);
        if (!status.Sucesso) return [];
        var arquivos = InterpretarStatus(status.Texto).Take(MaximoDeArquivos).ToList();
        if (arquivos.Count == 0) return arquivos;
        var numeros = await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("diff").Opcao("--numstat").Opcao("-z").Opcao("--no-renames").Argumento("HEAD").Opcao("--"), cancelar);
        if (!numeros.Sucesso) return arquivos;
        var porCaminho = new Dictionary<string, (int?, int?)>(StringComparer.Ordinal);
        foreach (var linha in numeros.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var partes = linha.Split('\t', 3);
            if (partes.Length == 3) porCaminho[partes[2]] = (Numero(partes[0]), Numero(partes[1]));
        }
        return [.. arquivos.Select(a => porCaminho.TryGetValue(a.Caminho, out var n) ? a with { Adicionadas = n.Item1, Removidas = n.Item2 } : a)];
    }

    /// <summary>Saída de <c>git status --porcelain -z</c>: renomeados trazem a origem no campo seguinte, que é pulado.</summary>
    public static IEnumerable<ArquivoDaWorktree> InterpretarStatus(string texto)
    {
        var campos = texto.Split('\0');
        for (var i = 0; i < campos.Length; i++)
        {
            var campo = campos[i];
            if (campo.Length < 4) continue;
            var xy = campo[..2];
            var codigo = xy == "??" ? "?" : xy.Contains('U') || xy is "AA" or "DD" ? "U" : (xy[0] != ' ' ? xy[0] : xy[1]).ToString();
            yield return new(codigo, campo[3..]);
            if (xy[0] is 'R' or 'C') i++;
        }
    }

    async Task<string> CriadaAPartirDeAsync(string pasta, string branch, CancellationToken cancelar)
    {
        var args = Git.Em(pasta).Comando("reflog").Argumento("show").Opcao("--format=%gs%x1f%ct").Opcao("--end-of-options").Argumento("refs/heads/" + branch);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return "";
        var linhas = saida.Linhas();
        return linhas.Count == 0 ? "" : OrigemDoReflog(linhas[^1]);
    }

    /// <summary>"branch: Created from main\u001f1734567890" vira "main · data"; vazio se não é uma criação.</summary>
    public static string OrigemDoReflog(string linha)
    {
        var partes = linha.Split('\u001f');
        const string Marca = "Created from ";
        var i = partes[0].IndexOf(Marca, StringComparison.Ordinal);
        if (i < 0) return "";
        var origem = partes[0][(i + Marca.Length)..].Trim();
        if (origem.StartsWith("refs/heads/", StringComparison.Ordinal)) origem = origem[11..];
        if (origem.Length == 40 && origem.All(Uri.IsHexDigit)) origem = origem[..9];
        return partes.Length > 1 && long.TryParse(partes[1], out var segundos)
            ? $"{origem} · {DateTimeOffset.FromUnixTimeSeconds(segundos).ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}"
            : origem;
    }

    static int? Numero(string texto) => int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
}
