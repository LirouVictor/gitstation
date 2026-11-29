using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GitStation.App.Controles;

/// <summary>
/// O logo do GitStation (hexágono com o G e o S encaixados), em vetor. Amarelo, verde-água, laranja e o azul claro do S
/// (#4D8DFF, lateral #3F7BE6, os mesmos do logo_desktop.svg e do gitstation.ico) são fixos em todos os temas; só o roxo
/// vem do tema (<c>Tema.MarcaRoxo</c>, que clareia sobre fundo escuro). Por DynamicResource: dentro da barra lateral, que
/// redefine esse recurso, o roxo pega a versão da lateral.
/// </summary>
public sealed class LogoGitStation : Viewbox
{
    public static readonly Color Laranja = Color.FromRgb(0xFE, 0x44, 0x01);
    public static readonly Color Azul = Color.FromRgb(0x4D, 0x8D, 0xFF);
    public static readonly Color AzulDaLateralDoS = Color.FromRgb(0x3F, 0x7B, 0xE6);

    const double Quadro = 390;

    static readonly Brush _amarelo = Fixo(0xFD, 0xBC, 0x02);
    static readonly Brush _verde = Fixo(0x02, 0xB7, 0xB3);
    static readonly Brush _laranja = Fixo(Laranja.R, Laranja.G, Laranja.B);
    static readonly Brush _azul = Fixo(Azul.R, Azul.G, Azul.B);
    static readonly Brush _azulDaLateral = Fixo(AzulDaLateralDoS.R, AzulDaLateralDoS.G, AzulDaLateralDoS.B);

    public LogoGitStation()
    {
        Stretch = Stretch.Uniform;
        SnapsToDevicePixels = true;
        // Mesmo desenho do logo_desktop.svg, mas recortado como o gitstation.ico: o hexágono (x 145–449, y 61–420) ocupa
        // 92% da altura do quadro, em vez dos 90% do quadro de 400 do arquivo.
        var quadro = new Canvas { Width = Quadro, Height = Quadro, RenderTransform = new TranslateTransform(-102, -45.5) };
        quadro.Children.Add(Parte("M145 153 297 61 449 153 416 171 297 97 176 171Z", _amarelo));
        quadro.Children.Add(Parte("M145 153 176 171 176 306 265 360 265 400 145 329Z", _verde));
        quadro.Children.Add(Parte("M449 153 416 171 416 313 298 381 298 420 449 328Z", null, "Tema.MarcaRoxo"));
        quadro.Children.Add(Parte(
            "M189 183 297 116 345 146 390 118 425 139 340 189 296 162 227 202 227 271 254 286 290 265 290 239 251 260 251 225 305 193 305 268 329 282 245 331 189 296Z",
            _laranja));
        quadro.Children.Add(Parte("M312 229 416 170 416 211 356 244 403 269 403 305 298 364 265 343 361 287 312 260Z", _azul));
        quadro.Children.Add(Parte("M265 343 298 364 298 420 265 400Z", _azulDaLateral));
        Child = new Border { Width = Quadro, Height = Quadro, ClipToBounds = false, Child = quadro };
    }

    /// <summary>"Git" em laranja e "Station" no azul claro do logo, como no logotipo, em todos os temas.</summary>
    public static TextBlock Nome(double tamanho)
    {
        var texto = new TextBlock { FontSize = tamanho, FontWeight = FontWeights.Bold };
        texto.Inlines.Add(new Run("Git") { Foreground = _laranja });
        texto.Inlines.Add(new Run("Station") { Foreground = _azul });
        return texto;
    }

    static Path Parte(string dados, Brush? fixo, string? recurso = null)
    {
        var parte = new Path { Data = Geometry.Parse(dados) };
        if (fixo is not null) parte.Fill = fixo;
        else parte.SetResourceReference(Shape.FillProperty, recurso!);
        return parte;
    }

    static SolidColorBrush Fixo(byte r, byte g, byte b)
    {
        var pincel = new SolidColorBrush(Color.FromRgb(r, g, b));
        pincel.Freeze();
        return pincel;
    }
}

/// <summary>O nome "GitStation" com as cores do logotipo, para usar no XAML.</summary>
public sealed class NomeGitStation : ContentControl
{
    public static readonly DependencyProperty TamanhoProperty = DependencyProperty.Register(
        nameof(Tamanho), typeof(double), typeof(NomeGitStation), new PropertyMetadata(16.0, (d, _) => ((NomeGitStation)d).Montar()));

    public NomeGitStation()
    {
        Focusable = false;
        IsTabStop = false;
        Montar();
    }

    public double Tamanho
    {
        get => (double)GetValue(TamanhoProperty);
        set => SetValue(TamanhoProperty, value);
    }

    void Montar() => Content = LogoGitStation.Nome(Tamanho);
}
