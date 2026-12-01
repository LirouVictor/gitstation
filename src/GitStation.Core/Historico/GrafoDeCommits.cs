namespace GitStation.Core.Historico;

public readonly record struct LigacaoDoGrafo(int De, int Para);
public sealed record LinhaDoGrafo(int Coluna, bool TemEntrada, IReadOnlyList<LigacaoDoGrafo> Continuacoes,
    IReadOnlyList<int> Pais, bool PaisOcultos, bool Merge);

public static class GrafoDeCommits
{
    public static IReadOnlyList<LinhaDoGrafo> Montar(IReadOnlyList<CommitLinha> commits)
    {
        var visiveis = commits.Select(c => c.Hash).ToHashSet(StringComparer.Ordinal);
        var abertas = new List<string>();
        var resultado = new List<LinhaDoGrafo>(commits.Count);
        foreach (var commit in commits)
        {
            var coluna = abertas.IndexOf(commit.Hash);
            var entrada = coluna >= 0;
            if (!entrada) coluna = abertas.Count;
            var seguintes = new List<string>(abertas);
            if (entrada) seguintes.RemoveAt(coluna);
            var pais = commit.Pais.Where(visiveis.Contains).ToArray();
            var inserir = coluna;
            foreach (var pai in pais)
                if (!seguintes.Contains(pai)) seguintes.Insert(inserir++, pai);
            var continuacoes = abertas.Select((hash, i) => (hash, i))
                .Where(p => p.hash != commit.Hash)
                .Select(p => new LigacaoDoGrafo(p.i, seguintes.IndexOf(p.hash))).ToArray();
            resultado.Add(new(coluna, entrada, continuacoes, pais.Select(p => seguintes.IndexOf(p)).ToArray(),
                pais.Length != commit.Pais.Count, commit.Merge));
            abertas = seguintes;
        }
        return resultado;
    }
}
