using System.Windows.Media;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;
using static GitStation.App.Tema.PapelDeCor;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>
/// Ajustes do usuário por cima do tema escolhido: a cor de destaque e a lateral clara.
/// O destaque refaz só o que nasce dele (hover, seleção da lateral e da grade, hover da grade); o resto da paleta
/// fica como o tema definiu. A lateral clara copia o centro para a lateral (no Claro do programa ela é azul-marinho).
/// </summary>
public sealed class AjusteDeDestaque : IAjusteDeTema
{
    public Color? Cor { get; set; }

    public bool LateralClara { get; set; }

    public DefinicaoDeTema Ajustar(DefinicaoDeTema tema)
    {
        if (Cor is null && !LateralClara) return tema;
        var p = DerivacaoDePaleta.Completar(tema.Cores, tema.Escuro);
        if (Cor is { } cor) TrocarDestaque(p, cor, tema.Escuro);
        if (LateralClara) DerivacaoDePaleta.LateralComoOCentro(p);
        return tema with { Cores = DerivacaoDePaleta.Finalizar(p, tema.Escuro) };
    }

    static void TrocarDestaque(Color[] p, Color cor, bool escuro)
    {
        var (r, g, b) = MedidasDeAparencia.Hover((cor.R, cor.G, cor.B));
        p[(int)Destaque] = cor;
        p[(int)DestaqueHover] = Color.FromRgb(r, g, b);
        p[(int)TextoSobreDestaque] = DerivacaoDePaleta.TextoSobre(cor);
        p[(int)SelLateral] = DerivacaoDePaleta.Mistura(p[(int)Painel], cor, escuro ? 0.32 : 0.2);
        p[(int)GradeSel] = DerivacaoDePaleta.Mistura(p[(int)Painel], cor, escuro ? 0.4 : 0.24);
        p[(int)GradeHover] = DerivacaoDePaleta.Mistura(p[(int)Painel], cor, escuro ? 0.08 : 0.06);

        var lateralEscura = DerivacaoDePaleta.LateralEscura(p);
        p[(int)SelNaLateral] = DerivacaoDePaleta.Mistura(p[(int)PainelLateral], cor, lateralEscura ? 0.4 : 0.24);
        p[(int)HoverNaLateral] = DerivacaoDePaleta.Mistura(p[(int)PainelLateral], cor, lateralEscura ? 0.08 : 0.06);
    }

    public static Color? Ler(string? hex)
    {
        if (MedidasDeAparencia.NormalizarCor(hex) is not { } n) return null;
        var rgb = Convert.ToInt32(n[1..], 16);
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }
}
