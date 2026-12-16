namespace GitStation.Core.Worktrees;

/// <summary>
/// O git não deixa a mesma branch aberta em duas pastas. O app pergunta antes do checkout em qual pasta ela está, para explicar
/// (e oferecer "Ir para essa worktree") em vez de só mostrar o erro do git.
/// </summary>
public static class BranchesAbertas
{
    /// <summary>A worktree (principal inclusive) em que <paramref name="branch"/> está aberta, fora a própria <paramref name="pasta"/>; nulo se em nenhuma.</summary>
    public static async Task<WorktreeGit?> OndeEstaAbertaAsync(GitAvancado avancado, string pasta, string branch, CancellationToken cancelar = default)
    {
        if (branch.Length == 0) return null;
        var lista = await avancado.WorktreesAsync(pasta, cancelar);
        return lista.EhOk ? Em(lista.Valor, pasta, branch) : null;
    }

    public static WorktreeGit? Em(IReadOnlyList<WorktreeGit> worktrees, string pasta, string branch) =>
        worktrees.FirstOrDefault(w => w.Branch == branch && !w.Prunavel && !GitAvancado.MesmaPasta(w.Caminho, pasta));

    /// <summary>Branch → nome da pasta em que está aberta ("pasta principal" para a principal).</summary>
    public static IReadOnlyDictionary<string, WorktreeGit> PorBranch(IReadOnlyList<WorktreeGit> worktrees) =>
        worktrees.Where(w => w.Branch.Length > 0 && !w.Prunavel).GroupBy(w => w.Branch, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    public static string NomeDaPasta(WorktreeGit worktree) => worktree.Principal ? Mensagens.Ler("WorktreePastaPrincipal") : worktree.Nome;
}
