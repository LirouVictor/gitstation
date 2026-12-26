namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Ordem dos projetos na grade: a salva nas preferências, mover e restaurar.</summary>
public sealed partial class GradeDeProjetosViewModel
{
    /// <summary>Só os projetos (não as worktrees), na ordem salva; as worktrees vêm logo depois do principal em <see cref="ComWorktrees"/>.</summary>
    IEnumerable<ItemDeProjeto> ProjetosNaOrdem()
    {
        var projetos = _todos.Where(i => !i.EhWorktree);
        if (_preferencias?.Valor.OrdemDosProjetos is not { Count: > 0 } ordem) return projetos;
        var posicoes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ordem.Count; i++)
            if (ordem[i] is { Length: > 0 } caminho) posicoes.TryAdd(caminho, i);
        return projetos.OrderBy(item => posicoes.GetValueOrDefault(item.Caminho, int.MaxValue));
    }

    internal void MoverProjeto(ItemDeProjeto item, MovimentoDeProjeto movimento)
    {
        if (_preferencias is null || item.EhWorktree) return;
        if (Agrupar)
        {
            MoverNoGrupo(item, movimento);
            return;
        }

        var ordem = ProjetosNaOrdem().ToList();
        var atual = ordem.FindIndex(i => i.Caminho.Equals(item.Caminho, StringComparison.OrdinalIgnoreCase));
        if (atual < 0) return;

        var destino = movimento switch
        {
            MovimentoDeProjeto.Inicio => 0,
            MovimentoDeProjeto.Cima => Math.Max(0, atual - 1),
            MovimentoDeProjeto.Baixo => Math.Min(ordem.Count - 1, atual + 1),
            _ => ordem.Count - 1,
        };
        MoverNaOrdem(ordem, atual, destino);
    }

    internal bool MoverProjeto(ItemDeProjeto item, ItemDeProjeto referencia, bool depois)
    {
        if (_preferencias is null || item == referencia || item.EhWorktree) return false;
        if (referencia.EhWorktree) referencia = _todos.First(i => !i.EhWorktree && i.Caminho.Equals(referencia.Projeto.WorktreeDe, StringComparison.OrdinalIgnoreCase));
        var ordem = ProjetosNaOrdem().ToList();
        var atual = ordem.IndexOf(item);
        var destino = ordem.IndexOf(referencia);
        if (atual < 0 || destino < 0) return false;
        return MoverNaOrdem(ordem, atual, destino + (depois ? 1 : 0) - (atual < destino ? 1 : 0));
    }

    bool MoverNaOrdem(List<ItemDeProjeto> ordem, int atual, int destino)
    {
        if (destino == atual || _preferencias is null) return false;
        var projeto = ordem[atual];
        ordem.RemoveAt(atual);
        ordem.Insert(destino, projeto);
        _preferencias.Alterar(p => p with { OrdemDosProjetos = [.. ordem.Select(i => i.Caminho)] });
        ReordenarLinhas();
        return true;
    }

    internal void RestaurarOrdem()
    {
        if (_preferencias?.Valor.OrdemDosProjetos is null) return;
        _preferencias.Alterar(p => p with { OrdemDosProjetos = null });
        ReordenarLinhas();
    }

    void ReordenarLinhas()
    {
        var visiveis = Visiveis.ToHashSet();
        var ordem = ComWorktrees(ProjetosNaOrdem(), Busca.Trim()).Where(visiveis.Contains).ToList();
        for (var i = 0; i < ordem.Count; i++)
        {
            var atual = Visiveis.IndexOf(ordem[i]);
            if (atual != i) Visiveis.Move(atual, i);
        }
    }
}
