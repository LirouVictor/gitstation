using System.Windows;
using System.Windows.Media;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public sealed class DesenhoDoGrafo : FrameworkElement
{
    public static readonly DependencyProperty LinhaProperty = DependencyProperty.Register(nameof(Linha), typeof(LinhaDoGrafo),
        typeof(DesenhoDoGrafo), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public LinhaDoGrafo? Linha
    {
        get => (LinhaDoGrafo?)GetValue(LinhaProperty);
        set => SetValue(LinhaProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Linha is not { } linha) return;
        var altura = ActualHeight;
        var meio = altura / 2;
        double X(int coluna) => Math.Min(ActualWidth - 5, 8 + coluna * 10);
        var neutra = TryFindResource("Tema.TextoFraco") as Brush ?? Brushes.Gray;
        var ativa = TryFindResource("Tema.Laranja") as Brush ?? Brushes.DarkOrange;
        var fio = new Pen(neutra, 1);
        var ramo = new Pen(ativa, 1.4);
        foreach (var ligacao in linha.Continuacoes)
            drawingContext.DrawLine(fio, new Point(X(ligacao.De), 0), new Point(X(ligacao.Para), altura));
        var ponto = new Point(X(linha.Coluna), meio);
        if (linha.TemEntrada) drawingContext.DrawLine(ramo, new Point(ponto.X, 0), ponto);
        foreach (var pai in linha.Pais) drawingContext.DrawLine(ramo, ponto, new Point(X(pai), altura));
        if (linha.PaisOcultos && linha.Pais.Count == 0)
            drawingContext.DrawLine(new Pen(ativa, 1) { DashStyle = DashStyles.Dot }, ponto, new Point(ponto.X, altura));
        var raio = linha.Merge ? 4.5 : 3;
        drawingContext.DrawEllipse(ativa, null, ponto, raio, raio);
    }
}
