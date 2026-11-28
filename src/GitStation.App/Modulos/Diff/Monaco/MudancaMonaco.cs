namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Uma mudança como o Monaco devolve (<c>ILineChange</c>): linhas de 1 em diante; fim 0 = aquele lado não tem linhas
/// (inserção pura ou remoção pura), e o início aponta a linha depois da qual o trecho entraria.
/// </summary>
internal sealed record MudancaMonaco(int EIni, int EFim, int DIni, int DFim)
{
    bool TemEsquerda => EFim > 0;

    bool TemDireita => DFim > 0;

    /// <summary>
    /// Linhas (do arquivo da esquerda e da direita) que a ação por trecho deve levar. Com seleção: as linhas alteradas dentro
    /// dela e, de cada mudança coberta por inteiro num lado, também o outro lado. Sem seleção: a mudança atual ou a do cursor.
    /// </summary>
    internal static (HashSet<int> Esquerda, HashSet<int> Direita) Linhas(IReadOnlyList<MudancaMonaco> mudancas,
        (bool Direita, int Inicio, int Fim)? selecao, int atual, int linhaDoCursor)
    {
        HashSet<int> esquerda = [], direita = [];
        if (selecao is not { } s)
        {
            var escolhida = atual >= 0 && atual < mudancas.Count ? mudancas[atual] : mudancas.FirstOrDefault(m => m.ContemNaDireita(linhaDoCursor));
            if (escolhida is not null) escolhida.Inteira(esquerda, direita);
            return (esquerda, direita);
        }
        foreach (var m in mudancas)
        {
            var (ini, fim, tem) = s.Direita ? (m.DIni, m.DFim, m.TemDireita) : (m.EIni, m.EFim, m.TemEsquerda);
            var mesmoLado = s.Direita ? direita : esquerda;
            if (tem)
            {
                for (var l = Math.Max(ini, s.Inicio); l <= Math.Min(fim, s.Fim); l++) mesmoLado.Add(l);
                if (ini >= s.Inicio && fim <= s.Fim) m.Inteira(esquerda, direita);
            }
            else if (ini + 1 >= s.Inicio && ini <= s.Fim) m.Inteira(esquerda, direita);
        }
        return (esquerda, direita);
    }

    bool ContemNaDireita(int linha) => TemDireita ? linha >= DIni && linha <= DFim : linha == DIni || linha == DIni + 1;

    void Inteira(HashSet<int> esquerda, HashSet<int> direita)
    {
        if (TemEsquerda) for (var l = EIni; l <= EFim; l++) esquerda.Add(l);
        if (TemDireita) for (var l = DIni; l <= DFim; l++) direita.Add(l);
    }
}
