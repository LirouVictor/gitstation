namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Quanto da altura livre fica com a grade e quanto com a Saída.</summary>
public readonly record struct AlturasDaTela(double Grade, double Saida);

/// <summary>
/// Regra de altura: a grade ocupa só as linhas visíveis (mais o cabeçalho) e a Saída fica com o resto, mas nunca com menos
/// do que o usuário arrastou (<c>preferida</c>) nem menos do mínimo; a grade nunca fica abaixo do mínimo e rola se faltar espaço.
/// Recolhida, a Saída é só o cabeçalho com a última linha e a grade fica com o resto.
/// </summary>
public static class CalculoDeAlturas
{
    public const double AlturaDaLinha = 32;
    public const double AlturaDoCabecalho = 34;
    public const double SaidaRecolhida = 32;

    /// <summary>Faixa da opção "Saída recolhida em faixa": cabe o resumo com as etiquetas.</summary>
    public const double SaidaEmFaixa = 38;

    public const double SaidaMinima = 96;
    public const double GradeMinima = AlturaDoCabecalho + (3 * AlturaDaLinha);
    public const double Divisoria = 8;

    /// <summary>Linhas que precisam continuar à vista acima da barra de ações flutuante, por menor que fique a grade.</summary>
    public const int LinhasAcimaDaBarra = 2;

    /// <param name="cabecalho">Altura real do cabeçalho da grade, medida na tela (o tema e a fonte mudam o valor).</param>
    /// <param name="linha">Altura real de uma linha da grade, medida na tela.</param>
    /// <param name="alturaRecolhida">Altura da Saída recolhida (<see cref="SaidaRecolhida"/> ou <see cref="SaidaEmFaixa"/>).</param>
    /// <param name="folga">Espaço a mais no pé da grade, onde flutua a barra de ações (opção Barra de ações flutuante).</param>
    public static AlturasDaTela Calcular(double disponivel, int linhasDaGrade, double preferida, bool recolhida,
        double cabecalho = AlturaDoCabecalho, double linha = AlturaDaLinha,
        double alturaRecolhida = SaidaRecolhida, double folga = 0)
    {
        var util = Math.Max(0, disponivel - Divisoria);
        if (recolhida) return new(Math.Max(0, util - alturaRecolhida), Math.Min(alturaRecolhida, util));

        var necessaria = cabecalho + (Math.Max(linhasDaGrade, 1) * linha) + 2 + folga;
        var saida = Math.Max(Math.Max(preferida, SaidaMinima), util - necessaria);
        saida = Math.Min(saida, TetoDaSaida(util, cabecalho, linha, folga, alturaRecolhida));
        saida = Math.Min(saida, util);
        return new(util - saida, saida);
    }

    /// <summary>
    /// Menor altura da grade. Com a barra flutuante (<paramref name="folga"/> &gt; 0), o cabeçalho, a barra e
    /// <see cref="LinhasAcimaDaBarra"/> linhas: a barra nunca cobre a grade inteira.
    /// </summary>
    public static double MinimaDaGrade(double cabecalho = AlturaDoCabecalho, double linha = AlturaDaLinha, double folga = 0) =>
        folga <= 0 ? GradeMinima : Math.Max(GradeMinima, cabecalho + folga + (LinhasAcimaDaBarra * linha) + 2);

    /// <summary>
    /// Maior altura da Saída aberta. Sem a barra flutuante, a Saída nunca fica abaixo de <see cref="SaidaMinima"/>. Com ela, a
    /// grade tem prioridade: em janela baixa a Saída encolhe até o tamanho recolhido para a barra não cobrir as linhas.
    /// </summary>
    static double TetoDaSaida(double util, double cabecalho, double linha, double folga, double alturaRecolhida) =>
        Math.Max(folga > 0 ? alturaRecolhida : SaidaMinima, util - MinimaDaGrade(cabecalho, linha, folga));

    /// <summary>Altura da Saída depois de arrastar a divisória por <paramref name="deslocamento"/> (positivo = para baixo).</summary>
    public static double AposArrastar(double alturaDaSaida, double deslocamento, double disponivel,
        double cabecalho = AlturaDoCabecalho, double linha = AlturaDaLinha, double folga = 0) =>
        Math.Clamp(alturaDaSaida - deslocamento, SaidaMinima,
            Math.Max(SaidaMinima, disponivel - Divisoria - MinimaDaGrade(cabecalho, linha, folga)));
}
