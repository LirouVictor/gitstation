using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GitStation.App.Icones;

/// <summary>
/// O logo do GitStation (<c>Recursos/gitstation.ico</c>) como ícone padrão das janelas e da barra de tarefas.
/// Vai o quadro do próprio decodificador de ICO: o WPF escolhe nele o tamanho certo para a barra (16/24/32) e para o
/// Alt+Tab (48/256), em vez de reduzir uma imagem só. Antes era um "G" desenhado na cor de destaque, que no Windows
/// parecia o quadrado do Menage.
/// </summary>
public static class IconeDoLogo
{
    public static readonly Uri Endereco = new("pack://application:,,,/GitStation;component/Recursos/gitstation.ico", UriKind.Absolute);

    static ImageSource? _logo;

    public static ImageSource Criar()
    {
        if (_logo is not null) return _logo;
        var decodificador = BitmapDecoder.Create(Endereco, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var quadro = decodificador.Frames.MaxBy(q => q.PixelWidth)!;
        if (!quadro.IsFrozen && quadro.CanFreeze) quadro.Freeze();
        _logo = quadro;
        return _logo;
    }
}
