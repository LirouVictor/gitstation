using static GitStation.Core.Diff.JuncaoConflito;

namespace GitStation.Core.Diff;

internal static class JuncaoSvn
{
    readonly record struct Limite(int Bloco, int Deslocamento);

    internal static JuncaoConflito Refinar(JuncaoConflito juncao, ArquivoTexto origem, ArquivoTexto atual, ArquivoTexto entrando)
    {
        if (juncao.Conflitos.Count == 0) return juncao;
        var blocos = LibSvnDiff.Comparar(origem, entrando, atual);
        if (blocos is null) return AlteracoesIndependentes.Juntar(juncao, origem.Linhas, atual.Linhas, entrando.Linhas);

        // Compare os estágios inteiros, mas aplique a saída somente nos marcadores ainda presentes no disco.
        var posicoes = AnaliseConflito.Analisar(atual.Linhas, entrando.Linhas, juncao.Resultado, juncao.Conflitos)
            .Pendentes.ToDictionary(p => p.Numero);
        var juncoes = new Dictionary<int, IReadOnlyList<LinhaDaJuncao>>();
        foreach (var c in juncao.Conflitos)
        {
            if (!posicoes.TryGetValue(c.Numero, out var p)) continue;
            var a = Localizar(atual.Linhas, c.Atual, p.AtualIni);
            var e = Localizar(entrando.Linhas, c.Entrando, p.EntrandoIni);
            if (a < 0 || e < 0) continue;
            var inicio = LocalizarLimite(blocos, a, e);
            var fim = LocalizarLimite(blocos, a + c.Atual.Count, e + c.Entrando.Count);
            if (inicio is not { } de || fim is not { } ate || de.Bloco > ate.Bloco) continue;
            var linhas = Recortar(blocos, de, ate, origem.Linhas, atual.Linhas, entrando.Linhas);
            if (linhas is [{ Conflito: { } mesmo }] &&
                mesmo.Atual.SequenceEqual(c.Atual, StringComparer.Ordinal) &&
                mesmo.Entrando.SequenceEqual(c.Entrando, StringComparer.Ordinal)) continue;
            juncoes.Add(c.Numero, linhas);
        }
        return juncao.AplicarJuncoes(juncoes);
    }

    static int Localizar(IReadOnlyList<string> lado, IReadOnlyList<string> trecho, int sugerido)
    {
        if (trecho.Count == 0) return sugerido;
        if (Confere(lado, trecho, sugerido)) return sugerido;
        var unico = -1;
        for (var i = 0; i <= lado.Count - trecho.Count; i++)
        {
            if (!Confere(lado, trecho, i)) continue;
            if (unico >= 0) return -1;
            unico = i;
        }
        return unico;
    }

    static bool Confere(IReadOnlyList<string> lado, IReadOnlyList<string> trecho, int inicio) =>
        inicio >= 0 && inicio <= lado.Count - trecho.Count &&
        trecho.SequenceEqual(lado.Skip(inicio).Take(trecho.Count), StringComparer.Ordinal);

    static Limite? LocalizarLimite(IReadOnlyList<TrechoSvn> blocos, int atual, int entrando)
    {
        for (var i = 0; i < blocos.Count; i++)
        {
            var b = blocos[i];
            var (a, e) = (atual - b.AtualInicio, entrando - b.EntrandoInicio);
            if (a == 0 && e == 0) return new(i, 0);
            if (b.Tipo == TipoTrechoSvn.Igual && a == e && a > 0 && a < b.AtualTotal) return new(i, a);
        }
        if (blocos.Count == 0) return null;
        var ultimo = blocos[^1];
        return atual == ultimo.AtualInicio + ultimo.AtualTotal && entrando == ultimo.EntrandoInicio + ultimo.EntrandoTotal
            ? new(blocos.Count, 0) : null;
    }

    static List<LinhaDaJuncao> Recortar(IReadOnlyList<TrechoSvn> blocos, Limite de, Limite ate,
        IReadOnlyList<string> origem, IReadOnlyList<string> atual, IReadOnlyList<string> entrando)
    {
        var resultado = new List<LinhaDaJuncao>();
        for (var i = de.Bloco; i < ate.Bloco || (i == ate.Bloco && ate.Deslocamento > 0); i++)
        {
            var b = blocos[i];
            if (b.Tipo == TipoTrechoSvn.Conflito)
            {
                resultado.Add(new("", new(0, atual.Skip(b.AtualInicio).Take(b.AtualTotal).ToArray(),
                    origem.Skip(b.BaseInicio).Take(b.BaseTotal).ToArray(), entrando.Skip(b.EntrandoInicio).Take(b.EntrandoTotal).ToArray())));
                continue;
            }
            var (lado, inicio, total) = b.Tipo == TipoTrechoSvn.Entrando
                ? (entrando, b.EntrandoInicio, b.EntrandoTotal) : (atual, b.AtualInicio, b.AtualTotal);
            var pular = i == de.Bloco ? de.Deslocamento : 0;
            var limite = i == ate.Bloco ? ate.Deslocamento : total;
            resultado.AddRange(lado.Skip(inicio + pular).Take(limite - pular).Select(l => new LinhaDaJuncao(l)));
        }
        return resultado;
    }
}
