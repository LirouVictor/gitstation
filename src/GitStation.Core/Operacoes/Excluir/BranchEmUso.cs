namespace GitStation.Core.Operacoes.Excluir;

/// <summary>Branch em uso num worktree (checkout, ou presa num rebase ou bisect): não pode ser apagada.</summary>
public static class BranchEmUso
{
    public static async Task<bool> VerificarAsync(IGit git, string repo, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("worktree").Argumento("list").Opcao("--porcelain").Opcao("-z");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return true;
        string? pasta = null;
        foreach (var campo in saida.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (campo == "branch " + referencia) return true;
            if (campo.StartsWith("worktree ", StringComparison.Ordinal)) pasta = campo[9..];
            if (campo == "detached" && pasta is not null && Directory.Exists(pasta) && await OperacaoUsaBranchAsync(git, pasta, referencia, cancelar)) return true;
        }
        return false;
    }

    // No rebase e no bisect, a branch em uso pode não ser o HEAD do worktree.
    static async Task<bool> OperacaoUsaBranchAsync(IGit git, string pasta, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(pasta).Comando("rev-parse").Opcao("--path-format=absolute")
            .Opcao("--git-path", "rebase-merge/head-name").Opcao("--git-path", "rebase-apply/head-name").Opcao("--git-path", "BISECT_START");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return true;
        foreach (var caminho in saida.Linhas())
        {
            if (!File.Exists(caminho)) continue;
            var branch = (await File.ReadAllTextAsync(caminho, cancelar)).Trim();
            if (branch == referencia || branch == referencia[11..]) return true;
        }
        return false;
    }
}
