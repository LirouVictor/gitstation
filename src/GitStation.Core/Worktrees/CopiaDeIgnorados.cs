namespace GitStation.Core.Worktrees;

/// <summary>
/// Arquivos que o git ignora (<c>.env</c>, <c>appsettings.Development.json</c>...) não vão para a worktree nova: o app copia os
/// escolhidos do principal. Só caminhos relativos que ficam dentro das duas pastas; o que já existe no destino não é tocado.
/// </summary>
public static class CopiaDeIgnorados
{
    /// <summary>Copia cada caminho (arquivo ou pasta); devolve um aviso por item que não deu para copiar.</summary>
    public static IReadOnlyList<string> Copiar(string origem, string destino, IReadOnlyList<string> caminhos)
    {
        var avisos = new List<string>();
        foreach (var relativo in caminhos.Select(c => c.Trim().Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar))
                     .Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Seguro(origem, relativo) is not { } de || Seguro(destino, relativo) is not { } para)
            {
                avisos.Add(Mensagens.Formatar("WorktreeCopiaForaDaPasta", relativo));
                continue;
            }
            try
            {
                if (File.Exists(de)) CopiarArquivo(de, para);
                else if (Directory.Exists(de)) CopiarPasta(de, para);
                else avisos.Add(Mensagens.Formatar("WorktreeCopiaNaoExiste", relativo));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                avisos.Add($"{relativo}: {ex.Message}");
            }
        }
        return avisos;
    }

    /// <summary>Caminho completo de <paramref name="relativo"/> dentro de <paramref name="raiz"/>; nulo se for absoluto ou escapar dela.</summary>
    public static string? Seguro(string raiz, string relativo)
    {
        if (Path.IsPathRooted(relativo)) return null;
        var baseCompleta = Path.GetFullPath(raiz).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var completo = Path.GetFullPath(Path.Combine(baseCompleta, relativo));
        return completo.StartsWith(baseCompleta, StringComparison.OrdinalIgnoreCase) && completo.Length > baseCompleta.Length ? completo : null;
    }

    static void CopiarArquivo(string de, string para)
    {
        if (File.Exists(para)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(para)!);
        File.Copy(de, para);
    }

    static void CopiarPasta(string de, string para)
    {
        foreach (var arquivo in Directory.EnumerateFiles(de, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            CopiarArquivo(arquivo, Path.Combine(para, Path.GetRelativePath(de, arquivo)));
    }
}
