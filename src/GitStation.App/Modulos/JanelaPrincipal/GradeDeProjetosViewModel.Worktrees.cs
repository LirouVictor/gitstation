using System.ComponentModel;
using System.IO;
using GitStation.Core.Projetos;
using GitStation.Core.Worktrees;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Worktrees como sub-linhas: cada uma logo abaixo do principal, na ordem do registro do git. Recolher o principal esconde as
/// dele (a marcação continua valendo, como na busca). Na busca, a worktree aparece se ela ou o principal casam.
/// </summary>
public sealed partial class GradeDeProjetosViewModel
{
    // Recolhido sobrevive a reconstruções (Atualizar status, worktree nova) e a reabrir o app: fica nas preferências da janela.
    HashSet<string>? _recolhidas;

    HashSet<string> WorktreesRecolhidas => _recolhidas ??= new(_preferencias?.Valor.WorktreesRecolhidas ?? [], StringComparer.OrdinalIgnoreCase);

    IEnumerable<Projeto> ProjetosEWorktrees()
    {
        var porPrincipal = _projetos.Worktrees.ToLookup(w => w.WorktreeDe, StringComparer.OrdinalIgnoreCase);
        foreach (var projeto in _projetos.Todos)
        {
            yield return projeto;
            foreach (var worktree in porPrincipal[projeto.Caminho]) yield return worktree;
        }
    }

    /// <summary>Contagem e recolhido de cada principal; bloqueio de cada worktree (lido do registro, sem processo).</summary>
    void LigarWorktrees()
    {
        var porPrincipal = _todos.Where(i => i.EhWorktree).ToLookup(i => i.Projeto.WorktreeDe, StringComparer.OrdinalIgnoreCase);
        foreach (var item in _todos)
        {
            if (item.EhWorktree)
            {
                item.Bloqueada = DeteccaoDeWorktree.RegistroDaPasta(item.Caminho) is { } registro && File.Exists(Path.Combine(registro, "locked"));
                continue;
            }
            item.QuantidadeDeWorktrees = porPrincipal[item.Caminho].Count();
            item.WorktreesExpandidas = !WorktreesRecolhidas.Contains(item.Caminho);
            item.PropertyChanged += AoMudarItem;
        }
    }

    void AoMudarItem(object? origem, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ItemDeProjeto.WorktreesExpandidas) || origem is not ItemDeProjeto item) return;
        var mudou = item.WorktreesExpandidas ? WorktreesRecolhidas.Remove(item.Caminho) : WorktreesRecolhidas.Add(item.Caminho);
        if (mudou) _preferencias?.Alterar(p => p with { WorktreesRecolhidas = WorktreesRecolhidas.Count == 0 ? null : [.. WorktreesRecolhidas] });
        Filtrar();
    }

    IEnumerable<ItemDeProjeto> ComWorktrees(IEnumerable<ItemDeProjeto> projetos, string busca)
    {
        var porPrincipal = _todos.Where(i => i.EhWorktree).ToLookup(i => i.Projeto.WorktreeDe, StringComparer.OrdinalIgnoreCase);
        foreach (var projeto in projetos)
        {
            var filhas = porPrincipal[projeto.Caminho];
            var casa = projeto.Corresponde(busca);
            var filhasQueCasam = casa ? filhas.ToList() : [.. filhas.Where(f => f.Corresponde(busca))];
            if (!casa && filhasQueCasam.Count == 0) continue;
            yield return projeto;
            // Buscando, a worktree que casa aparece mesmo com o principal recolhido.
            if (projeto.WorktreesExpandidas || (busca.Length > 0 && !casa))
                foreach (var filha in filhasQueCasam) yield return filha;
        }
    }

    /// <summary>A linha do principal de uma worktree (nula se ele não está no app).</summary>
    public ItemDeProjeto? PrincipalDe(ItemDeProjeto worktree) =>
        _todos.FirstOrDefault(i => !i.EhWorktree && i.Caminho.Equals(worktree.Projeto.WorktreeDe, StringComparison.OrdinalIgnoreCase));

    /// <summary>A linha da pasta (projeto ou worktree); expande o principal se ela estava escondida.</summary>
    public ItemDeProjeto? MostrarPasta(string caminho)
    {
        var item = _todos.FirstOrDefault(i => GitStation.Core.Operacoes.GitAvancado.MesmaPasta(i.Caminho, caminho));
        if (item is { EhWorktree: true } && PrincipalDe(item) is { WorktreesExpandidas: false } principal) principal.WorktreesExpandidas = true;
        return item;
    }
}
