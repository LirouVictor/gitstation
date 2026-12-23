using System.Windows;
using System.Windows.Media;
using static GitStation.App.Tema.PapelDeCor;

namespace GitStation.App.Tema;

/// <summary>
/// Converte um tema em recursos: <c>Tema.&lt;Papel&gt;</c> (pincel) e <c>Tema.&lt;Papel&gt;.Cor</c> (cor), mais as chaves
/// do WPF UI que precisam seguir a paleta. O WPF UI resolve as cores dos pincéis por StaticResource,
/// então trocar só a cor não basta: é o pincel que tem de ser substituído. Os preenchimentos dele são
/// translúcidos sobre o fundo e acompanham a paleta sozinhos, por isso não aparecem aqui.
/// </summary>
public static class DicionarioDoTema
{
    static readonly (string Chave, PapelDeCor Papel)[] _chavesDoWpfUi =
    [
        ("ApplicationBackgroundBrush", Fundo), ("WindowBackground", Fundo), ("WindowForeground", Texto),
        ("TextFillColorPrimaryBrush", Texto), ("TextFillColorSecondaryBrush", TextoFraco),
        ("TextFillColorTertiaryBrush", TextoFraco), ("TextFillColorDisabledBrush", TextoDesab),
        ("TextPlaceholderColorBrush", TextoFraco),
        ("CardBackground", Painel), ("CardBackgroundFillColorDefaultBrush", Painel),
        ("CardBackgroundFillColorSecondaryBrush", Cartao2), ("CardForeground", Texto), ("CardBorderBrush", Borda),
        ("CardStrokeColorDefaultBrush", Borda), ("DividerStrokeColorDefaultBrush", Borda),
        ("SolidBackgroundFillColorBaseBrush", Fundo), ("SolidBackgroundFillColorSecondaryBrush", Lateral),
        ("SolidBackgroundFillColorTertiaryBrush", Painel), ("SolidBackgroundFillColorQuarternaryBrush", PainelClaro),
        ("ContentDialogBackground", Painel), ("ContentDialogForeground", Texto), ("ContentDialogBorderBrush", Borda),
        ("ContentDialogSeparatorBorderBrush", Borda), ("ContentDialogTopOverlay", Painel),
        ("ContextMenuBackground", Painel), ("ContextMenuBorderBrush", Borda), ("ContextMenuForeground", Texto),
        ("FlyoutBackground", Painel), ("FlyoutBorderBrush", Borda),
        ("ToolTipBackground", PainelClaro), ("ToolTipBorderBrush", Borda), ("ToolTipForeground", Texto),
    ];

    // Texto dos botões primários: branco em todos os temas (no escuro o WPF UI poria preto).
    static readonly string[] _textoSobreDestaque =
    [
        "TextOnAccentFillColorPrimaryBrush", "AccentButtonForeground", "AccentButtonForegroundPointerOver",
    ];

    // Marcas sobre o destaque (interruptor ligado, checkbox, rádio, botão de alternar marcado, seleção de texto, botão
    // primário pressionado). Com texto branco ficam como o WPF UI desenha; com o texto escuro do destaque amarelo, seguem ele.
    static readonly string[] _marcasSobreDestaque =
    [
        "TextOnAccentFillColorSecondaryBrush", "TextOnAccentFillColorSelectedTextBrush", "AccentButtonForegroundPressed",
        "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed",
        "CheckBoxCheckGlyphForeground", "RadioButtonCheckGlyphFill",
        "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed",
    ];

    public static ResourceDictionary Montar(DefinicaoDeTema tema)
    {
        var dicionario = new ResourceDictionary();
        var mono = tema.Id is "mono-claro" or "mono-escuro";
        dicionario["Tema.Monocromatico"] = mono;
        var cafe = tema.Id is CatalogoDeTemas.IdCafeEscuro or CatalogoDeTemas.IdCafeClaro;
        dicionario["Tema.LogoCafe"] = cafe;

        // Contador parcial dos grupos na lateral ("3/9"). O mostarda do Café claro é escuro, para se ler no creme, e sumia no marrom.
        var contador = tema[Destaque];
        while (cafe && Contraste.Razao(contador, tema[PainelLateral]) < Contraste.TextoNormal)
            contador = DerivacaoDePaleta.Mistura(contador, tema[TextoLateral], 0.1);
        dicionario["Tema.ContadorDaLateral"] = Pincel(contador);
        dicionario["Tema.FundoStatus.Cor"] = tema[mono ? Texto : Azul];
        foreach (var papel in Enum.GetValues<PapelDeCor>())
        {
            dicionario[$"Tema.{papel}.Cor"] = tema[papel];
            dicionario[$"Tema.{papel}"] = Pincel(tema[papel]);
        }

        foreach (var (chave, papel) in new[]
                 {
                     ("TextoFraco", TextoFraco), ("Comando", Destaque), ("Titulo", Azul),
                     ("Ok", Verde), ("Aviso", Amarelo), ("Erro", Vermelho),
                 })
        {
            var cor = tema[papel];
            while (Contraste.Razao(cor, tema[PapelDeCor.Console]) < 7)
                cor = DerivacaoDePaleta.Mistura(cor, Colors.White, 0.2);
            dicionario[$"Tema.Console{chave}"] = Pincel(cor);
        }

        dicionario["Grade.FundoDoCabecalho"] = Pincel(FundoDoCabecalho(tema));

        var textoSobreDestaque = tema[TextoSobreDestaque];
        dicionario["Tema.TextoSobreCor"] = Pincel(textoSobreDestaque);
        foreach (var (chave, papel) in _chavesDoWpfUi) dicionario[chave] = Pincel(tema[papel]);
        foreach (var chave in _textoSobreDestaque) dicionario[chave] = Pincel(textoSobreDestaque);
        if (textoSobreDestaque != Colors.White)
            foreach (var chave in _marcasSobreDestaque) dicionario[chave] = Pincel(textoSobreDestaque);
        return dicionario;
    }

    /// <summary>
    /// Cabeçalho das grades: neutro em todo tema, sem o destaque (um laranja no cabeçalho não combina com qualquer destaque).
    /// No claro, o painel puxado para a borda; no escuro, o painel com um pouco do texto forte.
    /// </summary>
    internal static Color FundoDoCabecalho(DefinicaoDeTema tema) => tema.Escuro
        ? DerivacaoDePaleta.Mistura(tema[Painel], tema[TextoForte], 0.05)
        : DerivacaoDePaleta.Mistura(tema[Painel], tema[Borda], 0.33);

    static SolidColorBrush Pincel(Color cor)
    {
        var pincel = new SolidColorBrush(cor);
        pincel.Freeze();
        return pincel;
    }
}
