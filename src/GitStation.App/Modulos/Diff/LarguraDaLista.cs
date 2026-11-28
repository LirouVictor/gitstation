namespace GitStation.App.Modulos.Diff;

/// <summary>
/// Largura da lista "Arquivos" do diff: começa estreita e a divisória arrasta entre o mínimo e o máximo. O máximo também
/// respeita a janela, para o editor nunca ficar menor que a lista.
/// </summary>
public static class LarguraDaLista
{
    public const double Padrao = 240;
    public const double Minima = 180;
    public const double Maxima = 520;

    /// <summary>Maior largura permitida numa janela desta largura (no máximo 40% dela).</summary>
    public static double MaximaPara(double larguraDaJanela) =>
        larguraDaJanela <= 0 ? Maxima : Math.Clamp(larguraDaJanela * 0.4, Minima, Maxima);

    /// <summary>Largura válida: valor salvo inválido (0, NaN, fora da faixa) volta para a faixa ou para o padrão.</summary>
    public static double Ajustar(double largura, double larguraDaJanela = 0) =>
        double.IsFinite(largura) && largura > 0 ? Math.Clamp(largura, Minima, MaximaPara(larguraDaJanela)) : Padrao;

    /// <summary>Largura depois de arrastar a divisória por <paramref name="deslocamento"/> (positivo = para a direita).</summary>
    public static double AposArrastar(double largura, double deslocamento, double larguraDaJanela) =>
        Ajustar(largura + deslocamento, larguraDaJanela);
}
