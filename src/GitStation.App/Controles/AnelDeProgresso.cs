using System.Windows;
using System.Windows.Media;

namespace GitStation.App.Controles;

/// <summary>
/// Anel de progresso (contagem do fetch automático): trilho fraco e um arco a partir do topo, no sentido horário, com
/// <see cref="Valor"/> de 0 a 1. Desenhado em <c>OnRender</c>; a cor segue o recurso <c>Tema.Azul</c> do lugar onde está.
/// </summary>
public sealed class AnelDeProgresso : FrameworkElement
{
    public static readonly DependencyProperty ValorProperty = DependencyProperty.Register(
        nameof(Valor), typeof(double), typeof(AnelDeProgresso), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EspessuraProperty = DependencyProperty.Register(
        nameof(Espessura), typeof(double), typeof(AnelDeProgresso), new FrameworkPropertyMetadata(2.5, FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly DependencyProperty CorProperty = DependencyProperty.Register(
        "Cor", typeof(Brush), typeof(AnelDeProgresso), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly DependencyProperty CorDoTrilhoProperty = DependencyProperty.Register(
        "CorDoTrilho", typeof(Brush), typeof(AnelDeProgresso), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public AnelDeProgresso()
    {
        IsHitTestVisible = false;
        SetResourceReference(CorProperty, "Tema.Azul");
        SetResourceReference(CorDoTrilhoProperty, "Tema.Borda");
    }

    public double Valor
    {
        get => (double)GetValue(ValorProperty);
        set => SetValue(ValorProperty, value);
    }

    public double Espessura
    {
        get => (double)GetValue(EspessuraProperty);
        set => SetValue(EspessuraProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var raio = (Math.Min(RenderSize.Width, RenderSize.Height) - Espessura) / 2;
        if (raio <= 0) return;
        var centro = new Point(RenderSize.Width / 2, RenderSize.Height / 2);
        drawingContext.DrawEllipse(null, new Pen((Brush?)GetValue(CorDoTrilhoProperty), Espessura), centro, raio, raio);
        var valor = Math.Clamp(Valor, 0, 1);
        if (valor <= 0) return;

        var caneta = new Pen((Brush?)GetValue(CorProperty), Espessura) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (valor >= 0.999)
        {
            drawingContext.DrawEllipse(null, caneta, centro, raio, raio);
            return;
        }

        drawingContext.DrawGeometry(null, caneta, Arco(centro, raio, valor));
    }

    /// <summary>Arco do topo (meio-dia) até <paramref name="valor"/> da volta, no sentido horário.</summary>
    public static Geometry Arco(Point centro, double raio, double valor)
    {
        var angulo = 2 * Math.PI * Math.Clamp(valor, 0, 1);
        var inicio = new Point(centro.X, centro.Y - raio);
        var fim = new Point(centro.X + (raio * Math.Sin(angulo)), centro.Y - (raio * Math.Cos(angulo)));
        var geometria = new StreamGeometry();
        using (var contexto = geometria.Open())
        {
            contexto.BeginFigure(inicio, isFilled: false, isClosed: false);
            contexto.ArcTo(fim, new Size(raio, raio), 0, isLargeArc: valor > 0.5, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometria.Freeze();
        return geometria;
    }
}
