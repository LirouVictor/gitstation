using System.Numerics;

namespace GitStation.Core.Historico;

/// <summary>Consulta instantânea de "em quais branches está este commit", sem um <c>git branch --contains</c> por commit.</summary>
public sealed class MapaBranches
{
    readonly string[] _nomes;
    readonly Dictionary<string, int> _posicoes;
    readonly ulong[]?[] _mascaras;

    MapaBranches(string[] nomes, Dictionary<string, int> posicoes, ulong[]?[] mascaras) =>
        (_nomes, _posicoes, _mascaras) = (nomes, posicoes, mascaras);

    public int Branches => _nomes.Length;

    public int Commits => _posicoes.Count;

    public IReadOnlyList<string> De(string hash)
    {
        if (!_posicoes.TryGetValue(hash, out var posicao) || _mascaras[posicao] is not { } mascara) return [];
        var quantidade = 0;
        foreach (var palavra in mascara) quantidade += BitOperations.PopCount(palavra);
        var nomes = new List<string>(quantidade);
        for (var i = 0; i < mascara.Length; i++)
        {
            var palavra = mascara[i];
            while (palavra != 0)
            {
                nomes.Add(_nomes[(i * 64) + BitOperations.TrailingZeroCount(palavra)]);
                palavra &= palavra - 1;
            }
        }
        return nomes;
    }

    /// <summary>
    /// Propaga dos filhos para os pais máscaras imutáveis, compartilhadas quando o conjunto de branches é o mesmo.
    /// </summary>
    /// <param name="pontas">Nome da branch e hash da ponta.</param>
    /// <param name="linhas">Saída de <c>git rev-list --topo-order --parents</c>: filhos sempre antes dos pais.</param>
    /// <param name="cancelar">Interrompe a montagem se o mapa não for mais necessário.</param>
    public static MapaBranches Montar(IReadOnlyList<(string Nome, string Hash)> pontas, IReadOnlyList<string> linhas,
        CancellationToken cancelar = default)
    {
        cancelar.ThrowIfCancellationRequested();
        var posicoes = new Dictionary<string, int>(linhas.Count, StringComparer.Ordinal);
        for (var i = 0; i < linhas.Count; i++)
        {
            cancelar.ThrowIfCancellationRequested();
            var espaco = linhas[i].IndexOf(' ');
            posicoes[espaco < 0 ? linhas[i] : linhas[i][..espaco]] = i;
        }

        var branchesPorPonta = new Dictionary<int, List<int>>();
        for (var b = 0; b < pontas.Count; b++)
        {
            cancelar.ThrowIfCancellationRequested();
            if (!posicoes.TryGetValue(pontas[b].Hash, out var ponta)) continue;
            if (!branchesPorPonta.TryGetValue(ponta, out var indices)) branchesPorPonta[ponta] = indices = new(1);
            indices.Add(b);
        }

        var mascaras = new ulong[]?[linhas.Count];
        for (var i = 0; i < linhas.Count; i++)
        {
            cancelar.ThrowIfCancellationRequested();
            if (branchesPorPonta.TryGetValue(i, out var indices))
                mascaras[i] = AdicionarPontas(mascaras[i], indices);
            if (mascaras[i] is not { } mascara) continue;

            var linha = linhas[i];
            var espaco = linha.IndexOf(' ');
            while (espaco >= 0)
            {
                var inicio = espaco + 1;
                espaco = linha.IndexOf(' ', inicio);
                var pai = espaco < 0 ? linha[inicio..] : linha[inicio..espaco];
                if (posicoes.TryGetValue(pai, out var p)) mascaras[p] = Unir(mascaras[p], mascara);
            }
        }
        return new([.. pontas.Select(x => x.Nome)], posicoes, mascaras);
    }

    static ulong[] AdicionarPontas(ulong[]? mascara, List<int> indices)
    {
        var resultado = new ulong[Math.Max(mascara?.Length ?? 0, (indices[^1] >> 6) + 1)];
        mascara?.CopyTo(resultado, 0);
        foreach (var i in indices) resultado[i >> 6] |= 1UL << (i & 63);
        return resultado;
    }

    static ulong[] Unir(ulong[]? atual, ulong[] filho)
    {
        if (atual is null || ReferenceEquals(atual, filho)) return filho;
        var (maior, menor) = atual.Length >= filho.Length ? (atual, filho) : (filho, atual);
        ulong[]? uniao = null;
        for (var i = 0; i < menor.Length; i++)
        {
            var palavra = maior[i] | menor[i];
            if (palavra == maior[i]) continue;
            uniao ??= (ulong[])maior.Clone();
            uniao[i] = palavra;
        }
        return uniao ?? maior;
    }
}
