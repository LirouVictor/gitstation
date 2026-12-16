using GitStation.Core.Armazenamento;
using GitStation.App.Controles;
using GitStation.Core;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed record PreferenciasDaJanela(
    bool BarraRecolhida = false, bool SaidaRecolhida = false, double AlturaDaSaida = 190, bool FetchAutomatico = false,
    IReadOnlyList<string>? OrdemDaBarra = null, IReadOnlyList<string>? PilulasOcultas = null, bool SaidaDetalhada = false,
    string PaletaDaSintaxe = "", bool MostrarPasta = true, bool RecolherDiff = true, bool IgnorarEspacosDiff = true, bool IgnorarFimDeLinhaDiff = true,
    bool UmaColunaDiff = false, bool QuebrarLinhasDiff = false, double LarguraDaListaDiff = 240,
    IReadOnlyList<ColunaPreferida>? ColunasDosProjetos = null, IReadOnlyList<ColunaPreferida>? ColunasDosCommits = null,
    IReadOnlyList<string>? OrdemDosProjetos = null, IReadOnlyList<string>? ColunasOcultas = null,
    IReadOnlyList<string>? WorktreesRecolhidas = null, bool EsquecidosRecolhidos = false)
{
    public bool OcultarAvisoWebView { get; init; }

    /// <summary>Tamanho, posição e maximização de cada tipo de janela ao fechar (<see cref="LembrarJanela"/>).</summary>
    public IReadOnlyDictionary<string, PosicaoDeJanela>? Janelas { get; init; }

    public const string Nome = "janela-principal";
}

/// <summary>Estado da janela que sobrevive ao fechamento (barra lateral, Saída, fetch automático), por <see cref="Armazenamento{T}"/>.</summary>
public sealed class PreferenciasDaJanelaServico(IArmazenamento<PreferenciasDaJanela> armazenamento)
{
    PreferenciasDaJanela? _valor;

    public PreferenciasDaJanela Valor => _valor ??= armazenamento.Carregar().ValorOu(new PreferenciasDaJanela());

    internal event Action<GradeComLayout>? ColunasAlteradas;

    internal IReadOnlyList<ColunaPreferida>? LerColunas(GradeComLayout grade) =>
        grade == GradeComLayout.Projetos ? Valor.ColunasDosProjetos : Valor.ColunasDosCommits;

    internal void SalvarColunas(GradeComLayout grade, IReadOnlyList<ColunaPreferida>? colunas)
    {
        Alterar(p => grade == GradeComLayout.Projetos ? p with { ColunasDosProjetos = colunas } : p with { ColunasDosCommits = colunas });
        ColunasAlteradas?.Invoke(grade);
    }

    public Resultado<Nada> Alterar(Func<PreferenciasDaJanela, PreferenciasDaJanela> mudanca)
    {
        _valor = mudanca(Valor);
        return armazenamento.Salvar(_valor);
    }
}
