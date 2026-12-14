namespace GitStation.Core.Operacoes;

/// <summary>Consultas de vários projetos ao mesmo tempo, com o resultado na ordem recebida.</summary>
internal static class EmParalelo
{
    const int Limite = 6;

    /// <summary>Para o que fala com o servidor (fetch, pull, push): menos que as consultas locais, como o fetch automático.</summary>
    internal const int LimiteDeRede = 4;

    public static async Task<IReadOnlyList<TResultado>> MapearAsync<TItem, TResultado>(
        IEnumerable<TItem> itens, Func<TItem, CancellationToken, Task<TResultado>> mapear, CancellationToken cancelar)
    {
        var lista = itens.ToArray();
        var resultados = new TResultado[lista.Length];
        var opcoes = new ParallelOptions { MaxDegreeOfParallelism = Limite, CancellationToken = cancelar };
        await Parallel.ForEachAsync(Enumerable.Range(0, lista.Length), opcoes,
            async (i, c) => resultados[i] = await mapear(lista[i], c));
        return resultados;
    }
}
