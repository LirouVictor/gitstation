namespace GitStation.Core.Worktrees;

/// <param name="Nome">Nome do registro em <c>.git/worktrees</c> (o git usa o nome da pasta, com sufixo se repetir).</param>
/// <param name="Caminho">Pasta de trabalho da worktree, como o registro a guarda.</param>
/// <param name="MotivoDoBloqueio">Texto do <c>git worktree lock --reason</c>; vazio sem motivo ou sem bloqueio.</param>
public sealed record RegistroDeWorktree(string Nome, string Caminho, bool Bloqueada, string MotivoDoBloqueio, bool PastaExiste);

/// <summary>
/// Worktrees pelos arquivos da pasta .git, sem processo git (a grade lê isto a cada Atualizar status): a pasta de uma worktree
/// tem um arquivo <c>.git</c> com <c>gitdir: &lt;repo&gt;/.git/worktrees/&lt;nome&gt;</c>, e esse registro tem <c>commondir</c>
/// (o .git do principal) e <c>gitdir</c> (o caminho do <c>.git</c> da worktree). Submódulo também tem <c>.git</c> arquivo, mas
/// sem <c>commondir</c>: não é worktree.
/// </summary>
public static class DeteccaoDeWorktree
{
    /// <summary>Pasta do repositório principal se <paramref name="pasta"/> é uma worktree vinculada; nulo nos outros casos (e em repositório bare).</summary>
    public static string? PrincipalDe(string pasta)
    {
        var registro = RegistroDaPasta(pasta);
        if (registro is null) return null;
        var comum = LerCaminho(Path.Combine(registro, "commondir"), registro);
        if (comum is null || !Path.GetFileName(comum.TrimEnd('\\', '/')).Equals(".git", StringComparison.OrdinalIgnoreCase)) return null;
        return Normalizar(Path.GetDirectoryName(comum.TrimEnd('\\', '/'))!);
    }

    /// <summary>A pasta <c>.git/worktrees/&lt;nome&gt;</c> de uma worktree; nulo se a pasta não é worktree vinculada.</summary>
    public static string? RegistroDaPasta(string pasta)
    {
        var marcador = Path.Combine(pasta, ".git");
        if (!File.Exists(marcador)) return null;
        try
        {
            var linha = File.ReadLines(marcador).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.Ordinal));
            if (linha is null) return null;
            var registro = Path.GetFullPath(linha["gitdir:".Length..].Trim(), pasta);
            return File.Exists(Path.Combine(registro, "commondir")) ? registro : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Worktrees vinculadas registradas no repositório principal, na ordem do nome; vazio se não há ou não deu para ler.</summary>
    public static IReadOnlyList<RegistroDeWorktree> Registradas(string principal)
    {
        var pasta = Path.Combine(principal, ".git", "worktrees");
        if (!Directory.Exists(pasta)) return [];
        try
        {
            return [.. Directory.GetDirectories(pasta).Order(StringComparer.OrdinalIgnoreCase).Select(Ler).OfType<RegistroDeWorktree>()];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Branch aberta em cada pasta do repositório (principal e worktrees com pasta), pelo HEAD de cada uma: o histórico marca a
    /// etiqueta da branch que está aberta em outra pasta sem rodar o git.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BranchesAbertas(string principal)
    {
        var abertas = new Dictionary<string, string>(StringComparer.Ordinal);
        void Anotar(string head, string pasta)
        {
            if (LerTexto(head) is { } texto && texto.StartsWith("ref: refs/heads/", StringComparison.Ordinal)) abertas.TryAdd(texto[16..], pasta);
        }

        Anotar(Path.Combine(principal, ".git", "HEAD"), Normalizar(principal));
        var pasta = Path.Combine(principal, ".git", "worktrees");
        if (!Directory.Exists(pasta)) return abertas;
        foreach (var registro in Registradas(principal).Where(r => r.PastaExiste))
            Anotar(Path.Combine(pasta, registro.Nome, "HEAD"), registro.Caminho);
        return abertas;
    }

    static RegistroDeWorktree? Ler(string registro)
    {
        var marcador = LerCaminho(Path.Combine(registro, "gitdir"), registro);
        if (marcador is null) return null;
        var caminho = Normalizar(Path.GetDirectoryName(marcador.TrimEnd('\\', '/')) ?? marcador);
        var trava = Path.Combine(registro, "locked");
        var bloqueada = File.Exists(trava);
        var motivo = bloqueada ? LerTexto(trava) ?? "" : "";
        return new(Path.GetFileName(registro), caminho, bloqueada, motivo, File.Exists(Path.Combine(caminho, ".git")));
    }

    static string? LerCaminho(string arquivo, string relativoA) =>
        LerTexto(arquivo) is { Length: > 0 } texto ? SemErro(() => Path.GetFullPath(texto, relativoA)) : null;

    static string? LerTexto(string arquivo)
    {
        try
        {
            return File.Exists(arquivo) ? File.ReadAllText(arquivo).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static string? SemErro(Func<string> ler)
    {
        try
        {
            return ler();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    static string Normalizar(string caminho) => Path.GetFullPath(caminho).TrimEnd('\\', '/');
}
