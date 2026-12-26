namespace GitStation.Core.Estado;

public enum TomDaEtiqueta { Discreto, Amarelo, Vermelho, Azul, Verde }

public enum TipoDeBranch { Principal, Atividade, Detached, Desconhecida }

public enum TipoDeEtiquetaDoEstado { Texto, Alterado, NaoVersionado, Limpo, SemUpstream, UpstreamIndisponivel, EmDia, Operacao }

public sealed record EtiquetaDoEstado(string Texto, TomDaEtiqueta Tom)
{
    public TipoDeEtiquetaDoEstado Tipo { get; init; }
    public int Quantidade { get; init; }
}

/// <summary>Regras de como a grade descreve o estado de um projeto. Texto e tom; a cor de verdade é do tema.</summary>
public static class ApresentacaoDoEstado
{
    static readonly string[] _principais = ["develop", "main", "master"];

    public static TipoDeBranch TipoDaBranch(EstadoDoProjeto estado)
    {
        if (estado.Falha.Length > 0) return TipoDeBranch.Desconhecida;
        if (estado.Detached) return TipoDeBranch.Detached;
        var nome = estado.Branch;
        return _principais.Contains(nome, StringComparer.OrdinalIgnoreCase) || nome.StartsWith("release", StringComparison.OrdinalIgnoreCase)
            ? TipoDeBranch.Principal
            : TipoDeBranch.Atividade;
    }

    public static string TextoDaBranch(EstadoDoProjeto estado) =>
        estado.Falha.Length > 0 ? "" : estado.Detached ? $"detached ({estado.Head})" : estado.Branch;

    public static bool TemAlteracoes(EstadoDoProjeto estado) => Arquivos(estado) > 0 || estado.Operacao.Length > 0;

    public static int Arquivos(EstadoDoProjeto estado) => estado.Alteracoes + estado.NaoVersionados;

    public static IReadOnlyList<EtiquetaDoEstado> Situacao(EstadoDoProjeto estado)
    {
        if (estado.Falha.Length > 0) return [new(estado.Falha, TomDaEtiqueta.Vermelho)];

        List<EtiquetaDoEstado> etiquetas = [];
        if (estado.Conflitos > 0)
            etiquetas.Add(new(Plural.De(estado.Conflitos, "ArquivosEmConflito"), TomDaEtiqueta.Vermelho));
        if (estado.Operacao.Length > 0)
            etiquetas.Add(new(estado.Operacao, TomDaEtiqueta.Vermelho) { Tipo = TipoDeEtiquetaDoEstado.Operacao });
        if (estado.Alteracoes > 0)
            etiquetas.Add(new(Plural.De(estado.Alteracoes, "Alterados"), TomDaEtiqueta.Amarelo)
                { Tipo = TipoDeEtiquetaDoEstado.Alterado, Quantidade = estado.Alteracoes });
        if (estado.NaoVersionados > 0)
            etiquetas.Add(new(Plural.De(estado.NaoVersionados, "NaoVersionados"), TomDaEtiqueta.Amarelo)
                { Tipo = TipoDeEtiquetaDoEstado.NaoVersionado, Quantidade = estado.NaoVersionados });
        if (etiquetas.Count == 0)
            etiquetas.Add(new(Mensagens.Ler("EstadoLimpo"), TomDaEtiqueta.Discreto) { Tipo = TipoDeEtiquetaDoEstado.Limpo });
        return etiquetas;
    }

    public static IReadOnlyList<EtiquetaDoEstado> Origin(EstadoDoProjeto estado)
    {
        if (estado.Falha.Length > 0 || estado.Detached) return [];
        if (!estado.TemUpstream)
            return estado.Upstream.Length == 0
                ? [new(Mensagens.Ler("EstadoSemUpstream"), TomDaEtiqueta.Discreto) { Tipo = TipoDeEtiquetaDoEstado.SemUpstream }]
                : [new(Mensagens.Ler("EstadoUpstreamIndisponivel"), TomDaEtiqueta.Discreto) { Tipo = TipoDeEtiquetaDoEstado.UpstreamIndisponivel }];

        List<EtiquetaDoEstado> etiquetas = [];
        if (estado.Ahead > 0) etiquetas.Add(new($"↑{estado.Ahead}", TomDaEtiqueta.Azul));
        if (estado.Behind > 0) etiquetas.Add(new($"↓{estado.Behind}", TomDaEtiqueta.Amarelo));
        if (etiquetas.Count == 0) etiquetas.Add(new(Mensagens.Ler("EstadoEmDia"), TomDaEtiqueta.Discreto) { Tipo = TipoDeEtiquetaDoEstado.EmDia });
        return etiquetas;
    }
}
