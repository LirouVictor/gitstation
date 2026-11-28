using GitStation.Core.Armazenamento;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed record PreferenciasDaJanela(
    bool BarraRecolhida = false, bool SaidaRecolhida = false, double AlturaDaSaida = 190, bool FetchAutomatico = false,
    IReadOnlyList<string>? OrdemDaBarra = null, IReadOnlyList<string>? PilulasOcultas = null, bool SaidaDetalhada = false,
    string PaletaDaSintaxe = "", bool MostrarPasta = true, bool RecolherDiff = true, bool IgnorarEspacosDiff = true, bool IgnorarFimDeLinhaDiff = true,
    bool UmaColunaDiff = false, bool QuebrarLinhasDiff = false, string EditorExternoDiff = "", double LarguraDaListaDiff = 240)
{
    public const string Nome = "janela-principal";

    /// <summary>Largura da janela a partir da qual a coluna Pasta cabe sem apertar as outras.</summary>
    public const double LarguraMinimaParaPasta = 1180;

    /// <summary>A coluna Pasta aparece se o usuário não a escondeu (botão direito no cabeçalho) e se há espaço.</summary>
    public static bool PastaVisivel(bool preferida, double larguraDaJanela) => preferida && larguraDaJanela >= LarguraMinimaParaPasta;
}

/// <summary>Estado da janela que sobrevive ao fechamento (barra lateral, Saída, fetch automático), por <see cref="Armazenamento{T}"/>.</summary>
public sealed class PreferenciasDaJanelaServico(IArmazenamento<PreferenciasDaJanela> armazenamento)
{
    PreferenciasDaJanela? _valor;

    public PreferenciasDaJanela Valor => _valor ??= armazenamento.Carregar().ValorOu(new PreferenciasDaJanela());

    public void Alterar(Func<PreferenciasDaJanela, PreferenciasDaJanela> mudanca)
    {
        _valor = mudanca(Valor);
        armazenamento.Salvar(_valor);
    }
}
