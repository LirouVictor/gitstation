namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// Colunas opcionais da grade de commits conforme a largura do painel. No modo lado a lado cada painel tem ~600 px:
/// "Branches que contêm" e "Referências na ponta" saem primeiro (as duas continuam no detalhe e em "Ver branches").
/// </summary>
public static class ColunasDoHistorico
{
    public const double LarguraParaReferencias = 800;
    public const double LarguraParaBranches = 1000;

    public static (bool Branches, bool Referencias) Visiveis(double largura) =>
        (largura >= LarguraParaBranches, largura >= LarguraParaReferencias);
}
