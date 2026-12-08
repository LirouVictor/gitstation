namespace GitStation.Core.Operacoes;

/// <summary>
/// O git encerrado à força (Cancelar agora) não apaga o <c>index.lock</c> que criou, e todo git seguinte no repositório
/// falha com "index.lock exists". Só remove a trava criada enquanto o git interrompido rodava e que continua parada:
/// uma trava mais antiga, ou que some ou muda logo depois, é de outro git e fica.
/// </summary>
public static class TravaDoGitInterrompido
{
    static readonly TimeSpan Folga = TimeSpan.FromSeconds(1);

    /// <summary>Verdadeiro se havia uma trava abandonada pelo git interrompido e ela foi removida.</summary>
    /// <remarks>Pela hora de escrita: o Windows reaproveita a hora de criação de um arquivo apagado há pouco com o mesmo nome.</remarks>
    public static async Task<bool> RemoverAsync(string repo, DateTime inicioUtc, TimeSpan? espera = null)
    {
        if (PastaGit(repo) is not { } pasta) return false;
        var trava = new FileInfo(Path.Combine(pasta, "index.lock"));
        if (!trava.Exists) return false;
        var escrita = trava.LastWriteTimeUtc;
        if (escrita < inicioUtc - Folga) return false;
        await Task.Delay(espera ?? TimeSpan.FromMilliseconds(400));
        trava.Refresh();
        if (!trava.Exists || trava.LastWriteTimeUtc != escrita) return false;
        try
        {
            trava.Delete();
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>A pasta do git: <c>.git</c>, ou a que o arquivo <c>.git</c> aponta (worktree e submódulo).</summary>
    internal static string? PastaGit(string repo)
    {
        var ponto = Path.Combine(repo, ".git");
        if (Directory.Exists(ponto)) return ponto;
        if (!File.Exists(ponto)) return null;
        var linha = File.ReadLines(ponto).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.Ordinal));
        if (linha is null) return null;
        var destino = linha["gitdir:".Length..].Trim();
        return Path.GetFullPath(Path.IsPathRooted(destino) ? destino : Path.Combine(repo, destino));
    }
}
