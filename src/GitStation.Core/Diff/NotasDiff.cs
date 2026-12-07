namespace GitStation.Core.Diff;

/// <summary>Textos que explicam ao usuário uma mudança invisível.</summary>
public static class NotasDiff
{
    public static string Nota(ModeloDiff modelo, Par par) => par.Tipo switch
    {
        Trivial.FimDeLinha => Mensagens.Formatar("NotaFimDeLinha", NomeFim(modelo.Esquerda!.Fins[par.Esq]), NomeFim(modelo.Direita!.Fins[par.Dir])),
        Trivial.Espaco => Mensagens.Ler("NotaSoEspacos"),
        _ => Mensagens.Ler(modelo.GanhouBom ? "NotaGanhouBom" : "NotaPerdeuBom"),
    };

    /// <summary>Aviso âmbar acima do diff; vazio quando não há nada invisível.</summary>
    public static string Aviso(ModeloDiff modelo)
    {
        var partes = new List<string>();
        if (modelo.SoFimDeLinha > 0)
            partes.Add(Mensagens.Formatar("AvisoSoFimDeLinha", Plural.De(modelo.SoFimDeLinha, "LinhasMudaram"), ArquivoTexto.NomeDoFim(modelo.Esquerda!.FimDominante), ArquivoTexto.NomeDoFim(modelo.Direita!.FimDominante)));
        if (modelo.SoEspaco > 0) partes.Add(Mensagens.Formatar("AvisoSoEspacos", Plural.De(modelo.SoEspaco, "LinhasMudaram")));
        if (modelo.GanhouBom) partes.Add(Mensagens.Ler("AvisoGanhouBom"));
        if (modelo.PerdeuBom) partes.Add(Mensagens.Ler("AvisoPerdeuBom"));
        if (modelo.MudouCodificacao) partes.Add(Mensagens.Formatar("AvisoCodificacao", modelo.Esquerda!.NomeCodificacao, modelo.Direita!.NomeCodificacao));
        return partes.Count == 0 ? "" : Mensagens.Formatar("AvisoInvisivel", string.Join("   •   ", partes));
    }

    static string NomeFim(FimDeLinha fim) => fim switch
    {
        FimDeLinha.CrLf => "CRLF",
        FimDeLinha.Lf => "LF",
        _ => Mensagens.Ler("NotaSemQuebra"),
    };
}
