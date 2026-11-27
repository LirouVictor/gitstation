namespace GitStation.Core.Diff;

public sealed record CodigoMovido(IReadOnlyDictionary<int, int> Origem, IReadOnlyDictionary<int, int> Destino)
{
    public static CodigoMovido Detectar(ModeloDiff modelo)
    {
        var removidas = new Dictionary<(string, string), int>();
        var adicionadas = new Dictionary<(string, string), int>();
        foreach (var segmento in modelo.Segmentos.Where(s => !s.Igual && !s.SoInvisivel))
        {
            Indexar(removidas, modelo.Esq, segmento.EIni, segmento.ELen);
            Indexar(adicionadas, modelo.Dir, segmento.DIni, segmento.DLen);
        }
        var origem = new Dictionary<int, int>();
        var destino = new Dictionary<int, int>();
        foreach (var (par, e) in removidas)
        {
            if (e < 0 || !adicionadas.TryGetValue(par, out var d) || d < 0 || e == d) continue;
            origem[e] = d;
            origem[e + 1] = d + 1;
            destino[d] = e;
            destino[d + 1] = e + 1;
        }
        return new(origem, destino);
    }

    static void Indexar(Dictionary<(string, string), int> indice, IReadOnlyList<string> linhas, int inicio, int tamanho)
    {
        for (var i = inicio; i + 1 < inicio + tamanho; i++)
        {
            var par = (linhas[i], linhas[i + 1]);
            if (string.IsNullOrWhiteSpace(par.Item1) && string.IsNullOrWhiteSpace(par.Item2)) continue;
            if (!indice.TryAdd(par, i)) indice[par] = -1;
        }
    }
}
