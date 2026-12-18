namespace GitStation.Core.Diff;

internal static class Numstat
{
    internal static IReadOnlyList<(string Caminho, string? Antigo, int? Adicoes, int? Remocoes)> Ler(string saida)
    {
        var lista = new List<(string, string?, int?, int?)>();
        var partes = saida.Split('\0');
        for (var i = 0; i < partes.Length; i++)
        {
            var campos = partes[i].TrimStart('\n', '\r').Split('\t', 3);
            if (campos.Length < 3) continue;
            int? Contagem(string valor) => int.TryParse(valor, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
            var (adicoes, remocoes) = (Contagem(campos[0]), Contagem(campos[1]));
            if (campos[2].Length > 0)
            {
                lista.Add((campos[2], null, adicoes, remocoes));
                continue;
            }
            if (i + 2 >= partes.Length) break;
            lista.Add((partes[i + 2], partes[i + 1], adicoes, remocoes));
            i += 2;
        }
        return lista;
    }
}
