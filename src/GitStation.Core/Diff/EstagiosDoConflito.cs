using System.Text;

namespace GitStation.Core.Diff;

/// <summary>Um estágio do índice (1 origem, 2 atual, 3 entrando): o id do blob e o conteúdo; nulos quando o lado não tem o arquivo.</summary>
internal readonly record struct Estagio(string? Id, byte[]? Conteudo);

/// <summary>
/// Os três estágios de um arquivo em conflito num processo só (<c>git cat-file --batch</c>), em vez de um <c>git show</c> por estágio.
/// Como a leitura corre junto com a do estado, o conteúdo só vale se os ids batem com os do índice que o estado leu.
/// </summary>
internal static class EstagiosDoConflito
{
    /// <summary>Quebra de linha no caminho separaria os pedidos do lote; aí cada estágio é lido à parte.</summary>
    public static bool PodeLerEmLote(string arquivo) => !arquivo.Contains('\n') && !arquivo.Contains('\r');

    public static GitArgs Comando(string repo, string arquivo) =>
        Git.Em(repo).Comando("cat-file").Opcao("--batch")
            .ComEntrada(Encoding.UTF8.GetBytes($":1:{arquivo}\n:2:{arquivo}\n:3:{arquivo}\n"));

    /// <summary>Saída do lote: por pedido, "id tipo tamanho\n" + conteúdo + "\n", ou "nome missing\n". Nulo se a saída não fecha.</summary>
    public static Estagio[]? Ler(byte[] saida, int pedidos = 3)
    {
        var estagios = new Estagio[pedidos];
        var posicao = 0;
        for (var i = 0; i < estagios.Length; i++)
        {
            var fim = Array.IndexOf(saida, (byte)'\n', posicao);
            if (fim < 0) return null;
            var partes = Encoding.UTF8.GetString(saida, posicao, fim - posicao).Split(' ');
            posicao = fim + 1;
            if (partes is [.., "missing" or "ambiguous"]) continue;
            if (partes.Length != 3 || !int.TryParse(partes[2], out var tamanho) || tamanho < 0 || posicao + tamanho > saida.Length)
                return null;
            estagios[i] = partes[1] == "blob" ? new Estagio(partes[0], saida.AsSpan(posicao, tamanho).ToArray()) : new Estagio(partes[0], null);
            posicao += tamanho + 1;
        }
        return estagios;
    }

    /// <summary>Ids por estágio na saída de <c>ls-files --unmerged -z</c> ("modo id estágio\tcaminho\0").</summary>
    public static string?[] DoIndice(string indice)
    {
        var ids = new string?[3];
        foreach (var entrada in indice.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var cabecalho = entrada.Split('\t', 2)[0].Split(' ');
            if (cabecalho.Length == 3 && cabecalho[2] is ("1" or "2" or "3")) ids[cabecalho[2][0] - '1'] = cabecalho[1];
        }
        return ids;
    }

    public static bool Conferem(string indice, IReadOnlyList<Estagio> lidos)
    {
        var ids = DoIndice(indice);
        for (var i = 0; i < ids.Length; i++)
        {
            if (!string.Equals(ids[i], lidos[i].Id, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
