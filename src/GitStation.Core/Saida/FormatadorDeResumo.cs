using GitStation.Core.Operacoes;

namespace GitStation.Core.Saida;

/// <summary>Como o resultado completo de um lote aparece na Saída.</summary>
public static class FormatadorDeResumo
{
    public static IReadOnlyList<LinhaDeSaida> Linhas(IResumoDoLote resumo, DateTime hora)
    {
        List<LinhaDeSaida> linhas = [new(hora, Titulo(resumo), TipoDeLinha.Titulo)];
        linhas.AddRange(resumo.Linhas.Select(l => new LinhaDeSaida(hora, Linha(l.Projeto, l.Situacao, l.Mensagem), Tipo(l.Situacao))));
        if (resumo.NaoExecutados.Count > 0)
            linhas.Add(new(hora, Mensagens.Formatar("ResumoNaoExecutados", string.Join(", ", resumo.NaoExecutados)), TipoDeLinha.Aviso));
        linhas.AddRange(resumo.Observacoes.Select(o => new LinhaDeSaida(hora, "  " + o.Texto, o.Situacao is { } s ? Tipo(s) : TipoDeLinha.Fraco)));
        return linhas;
    }

    /// <summary>Primeira linha do resumo na Saída; a Atividade da lateral a procura para rolar até a operação.</summary>
    public static string Titulo(IResumoDoLote resumo) => $"== {resumo.Operacao}: {Totais(resumo)} ==";

    public static string Totais(IResumoDoLote resumo) =>
        Mensagens.Formatar("ResumoTotais", resumo.Oks, resumo.Avisos, resumo.Erros) + (resumo.Interrompido ? Mensagens.Ler("ResumoInterrompido") : "");

    /// <summary>"  ✓ projeto: mensagem", igual no resumo e no fim de cada projeto do lote em paralelo.</summary>
    public static string Linha(string projeto, Situacao situacao, string mensagem) => $"  {Marca(situacao)} {projeto}: {mensagem}";

    public static TipoDeLinha Tipo(Situacao situacao) => situacao switch
    {
        Situacao.Erro => TipoDeLinha.Erro,
        Situacao.Aviso => TipoDeLinha.Aviso,
        _ => TipoDeLinha.Ok,
    };

    static string Marca(Situacao situacao) => situacao switch { Situacao.Erro => "×", Situacao.Aviso => "!", _ => "✓" };
}
