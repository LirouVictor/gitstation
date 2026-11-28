namespace GitStation.App.Tema;

/// <summary>
/// Posição de cada cor na paleta. Todo tema tem as mesmas posições; a ordem é a de <see cref="PaletasBase"/>.
/// As paletas de base podem parar em <see cref="ConsoleBotaoHover"/>: o resto é completado pela derivação.
/// </summary>
public enum PapelDeCor
{
    Fundo, Painel, PainelClaro, Lateral, Borda,
    Texto, TextoFraco, TextoForte,
    Destaque, DestaqueHover, Verde, Amarelo, Laranja, Vermelho, Azul,
    Cartao2, BotaoSutil, BotaoHover, HoverLateral, SelLateral, Contador, GradeLinha, GradeSel,
    Desab, TextoDesab, InterrOff,
    GrupoWeb, GrupoFw, GrupoApp, GrupoTc, GradeHover,
    Console, ConsoleTexto, ConsoleBotao, ConsoleBotaoHover,

    // Barra lateral: no Claro do programa ela é azul-marinho, com texto e cartões próprios.
    // Nos outros temas repete o centro (ver DerivacaoDePaleta.Completar).
    FundoLateral, TextoLateral, TextoFracoLateral, PainelLateral, BordaLateral, HoverNaLateral, SelNaLateral,

    // Azul e roxo do logo: escurecidos sobre fundo claro, clareados sobre fundo escuro (no centro e na lateral).
    MarcaAzul, MarcaRoxo, MarcaAzulLateral, MarcaRoxoLateral,

    // Texto sobre o destaque (botão primário, pílula marcada, interruptor ligado): branco, menos onde o branco não se lê
    // (destaque amarelo), e aí escuro. Fica fora da regra de cores únicas e da de "claro sem branco puro".
    TextoSobreDestaque,
}
