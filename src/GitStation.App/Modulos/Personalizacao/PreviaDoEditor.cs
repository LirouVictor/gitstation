using System.Windows.Media;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Modulos.Personalizacao;

/// <summary>Pincéis da prévia do tema do editor na Personalização: um trecho de código com uma linha removida e uma inserida.</summary>
public sealed record PreviaDoEditor(
    Brush Fundo, Brush Texto, Brush Numeros, Brush Comentario, Brush PalavraChave, Brush Cadeia, Brush Numero, Brush Tipo,
    Brush Anotacao, Brush Inserido, Brush Removido)
{
    public static PreviaDoEditor De(PaletaDoEditor p)
    {
        var s = p.Sintaxe;
        var alfa = (byte)(p.Claro ? 0x4D : 0x40);
        return new(Pincel(p.Fundo), Pincel(p.Texto), Pincel(p.Numeros), Pincel(s.Comentario), Pincel(s.PalavraChave), Pincel(s.Texto),
            Pincel(s.Numero), Pincel(s.Tipo), Pincel(s.Anotacao), Pincel(p.Inserido, alfa), Pincel(p.Removido, alfa));
    }

    static SolidColorBrush Pincel(string hex, byte alfa = 0xFF)
    {
        var cor = (Color)ColorConverter.ConvertFromString(hex);
        var pincel = new SolidColorBrush(Color.FromArgb(alfa, cor.R, cor.G, cor.B));
        pincel.Freeze();
        return pincel;
    }
}
