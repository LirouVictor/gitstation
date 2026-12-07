using System.Collections.ObjectModel;

namespace GitStation.App.Controles;

/// <summary>
/// Lista que vai a um novo conteúdo só com as diferenças. Esvaziar e adicionar tudo de novo recria todas as linhas da grade
/// (e, agrupada, refaz os grupos); assim quem continua na lista mantém a linha já criada.
/// </summary>
public sealed class ColecaoSincronizada<T> : ObservableCollection<T>
{
    public void Sincronizar(IReadOnlyList<T> alvo)
    {
        var manter = new HashSet<T>(alvo);
        for (var i = Count - 1; i >= 0; i--)
            if (!manter.Contains(this[i])) RemoveAt(i);
        for (var i = 0; i < alvo.Count; i++)
        {
            if (i < Count && EqualityComparer<T>.Default.Equals(this[i], alvo[i])) continue;
            var atual = IndexOf(alvo[i]);
            if (atual > i) Move(atual, i);
            else Insert(i, alvo[i]);
        }
    }
}
