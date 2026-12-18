namespace GitStation.Core.Diff;

/// <summary>Junta edições contíguas que o Git deixou no mesmo marcador, quando cada lado alterou linhas distintas da base.</summary>
internal static class AlteracoesIndependentes
{
    internal static JuncaoConflito Juntar(JuncaoConflito juncao, IReadOnlyList<string> origem,
        IReadOnlyList<string> atual, IReadOnlyList<string> entrando)
    {
        if (juncao.Conflitos.Count == 0) return juncao;
        var linhasAtual = Indexar(atual);
        var linhasEntrando = Indexar(entrando);
        var mapaAtual = BlocosDiff.Entre(atual, origem);
        var mapaEntrando = BlocosDiff.Entre(entrando, origem);
        var juncoes = new Dictionary<int, IReadOnlyList<JuncaoConflito.LinhaDaJuncao>>();
        foreach (var c in juncao.Conflitos)
        {
            var a = Localizar(c.Atual, atual, linhasAtual);
            var e = Localizar(c.Entrando, entrando, linhasEntrando);
            if (a < 0 || e < 0) continue;
            var inicio = FronteiraComum(mapaAtual, a, mapaEntrando, e);
            var fim = FronteiraComum(mapaAtual, a + c.Atual.Count, mapaEntrando, e + c.Entrando.Count);
            if (inicio < 0 || fim < inicio) continue;
            var baseDoTrecho = origem.Skip(inicio).Take(fim - inicio).ToArray();
            if (c.Base.Count != 0 && !baseDoTrecho.SequenceEqual(c.Base, StringComparer.Ordinal)) continue;
            var linhas = Combinar(baseDoTrecho, c.Atual, c.Entrando);
            if (linhas is not null) juncoes.Add(c.Numero, linhas.Select(linha => new JuncaoConflito.LinhaDaJuncao(linha)).ToArray());
        }
        return juncao.AplicarJuncoes(juncoes);
    }

    static ILookup<string, int> Indexar(IReadOnlyList<string> lado) =>
        Enumerable.Range(0, lado.Count).ToLookup(i => lado[i], StringComparer.Ordinal);

    // O contexto no disco pode ter sido editado. Só use um trecho que ocorra uma única vez no estágio.
    static int Localizar(IReadOnlyList<string> trecho, IReadOnlyList<string> lado, ILookup<string, int> linhas)
    {
        if (trecho.Count == 0) return -1;
        var achado = -1;
        foreach (var inicio in linhas[trecho[0]])
        {
            if (!trecho.SequenceEqual(lado.Skip(inicio).Take(trecho.Count), StringComparer.Ordinal)) continue;
            if (achado >= 0) return -1;
            achado = inicio;
        }
        return achado;
    }

    static int FronteiraComum(IReadOnlyList<Bloco> atual, int linhaAtual, IReadOnlyList<Bloco> entrando, int linhaEntrando)
    {
        var (a, e) = (Fronteira(atual, linhaAtual), Fronteira(entrando, linhaEntrando));
        var minimo = Math.Max(a.Minimo, e.Minimo);
        return minimo == Math.Min(a.Maximo, e.Maximo) ? minimo : -1;
    }

    // Uma remoção pode representar qualquer ponto do intervalo removido. A fronteira do outro lado precisa fixá-lo.
    static (int Minimo, int Maximo) Fronteira(IReadOnlyList<Bloco> blocos, int linha)
    {
        var deslocamento = 0;
        foreach (var b in blocos)
        {
            if (linha < b.AIni) break;
            if (linha == b.AIni) return (b.BIni, b.ALen == 0 ? b.BIni + b.BLen : b.BIni);
            if (linha < b.AIni + b.ALen) return (0, -1);
            deslocamento = b.BIni + b.BLen - b.AIni - b.ALen;
        }
        return (linha + deslocamento, linha + deslocamento);
    }

    static List<string>? Combinar(IReadOnlyList<string> origem, IReadOnlyList<string> atual, IReadOnlyList<string> entrando)
    {
        var alteracoes = BlocosDiff.Entre(origem, atual).Select(b => (Bloco: b, Lado: atual))
            .Concat(BlocosDiff.Entre(origem, entrando).Select(b => (Bloco: b, Lado: entrando)))
            .OrderBy(a => a.Bloco.AIni).ThenBy(a => a.Bloco.ALen);
        var resultado = new List<string>();
        var cursor = 0;
        var ultimaInsercao = -1;
        foreach (var (b, lado) in alteracoes)
        {
            if (b.AIni < cursor || (b.ALen == 0 && b.AIni == ultimaInsercao)) return null;
            resultado.AddRange(origem.Skip(cursor).Take(b.AIni - cursor));
            resultado.AddRange(lado.Skip(b.BIni).Take(b.BLen));
            cursor = b.AIni + b.ALen;
            if (b.ALen == 0) ultimaInsercao = b.AIni;
        }
        resultado.AddRange(origem.Skip(cursor));
        return resultado;
    }
}
