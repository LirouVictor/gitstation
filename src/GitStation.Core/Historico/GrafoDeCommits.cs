namespace GitStation.Core.Historico;

public readonly record struct LigacaoDoGrafo(int De, int Para);
public sealed record LinhaDoGrafo(int Coluna, bool TemEntrada, IReadOnlyList<LigacaoDoGrafo> Continuacoes,
    IReadOnlyList<int> Pais, bool PaisOcultos, bool Merge);

public static class GrafoDeCommits
{
    public static IReadOnlyList<LinhaDoGrafo> Montar(IReadOnlyList<CommitLinha> commits) =>
        Montar(commits, CancellationToken.None);

    public static IReadOnlyList<LinhaDoGrafo> Montar(IReadOnlyList<CommitLinha> commits, CancellationToken cancelar)
    {
        cancelar.ThrowIfCancellationRequested();
        var visiveis = commits.Select(c => c.Hash).ToHashSet(StringComparer.Ordinal);
        var abertas = new List<string>();
        var resultado = new List<LinhaDoGrafo>(commits.Count);
        foreach (var commit in commits)
        {
            cancelar.ThrowIfCancellationRequested();
            var quantidadeAnterior = abertas.Count;
            var coluna = abertas.IndexOf(commit.Hash);
            var entrada = coluna >= 0;
            if (entrada) abertas.RemoveAt(coluna);
            else coluna = quantidadeAnterior;
            var pais = commit.Pais.Where(visiveis.Contains).ToArray();
            var inserir = coluna;
            foreach (var pai in pais)
                if (!abertas.Contains(pai)) abertas.Insert(inserir++, pai);

            var deslocamento = abertas.Count - quantidadeAnterior;
            var continuacoes = new LigacaoDoGrafo[quantidadeAnterior - (entrada ? 1 : 0)];
            for (int i = 0; i < continuacoes.Length; i++)
            {
                // Só as trilhas à direita da coluna alterada mudam de posição.
                var anterior = i < coluna ? i : i + 1;
                continuacoes[i] = new(anterior, anterior < coluna ? anterior : anterior + deslocamento);
            }
            resultado.Add(new(coluna, entrada, continuacoes, pais.Select(p => abertas.IndexOf(p)).ToArray(),
                pais.Length != commit.Pais.Count, commit.Merge));
        }
        return resultado;
    }
}
