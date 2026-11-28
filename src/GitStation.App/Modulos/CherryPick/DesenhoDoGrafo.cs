using System.Windows;
using System.Windows.Media;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public sealed class DesenhoDoGrafo : FrameworkElement
{
    /// <summary>
    /// Cor de cada coluna do grafo, em rodízio: as cinco cores do logo (laranja, azul, verde-água, roxo e amarelo) na versão
    /// do tema, que já passa no contraste sobre o painel claro ou escuro.
    /// </summary>
    public static IReadOnlyList<string> CoresDasColunas { get; } = ["Tema.Laranja", "Tema.MarcaAzul", "Tema.Verde", "Tema.MarcaRoxo", "Tema.Amarelo"];

    public static readonly DependencyProperty LinhaProperty = DependencyProperty.Register(nameof(Linha), typeof(LinhaDoGrafo),
        typeof(DesenhoDoGrafo), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public LinhaDoGrafo? Linha
    {
        get => (LinhaDoGrafo?)GetValue(LinhaProperty);
        set => SetValue(LinhaProperty, value);
    }

    /// <summary>Recurso da cor da coluna. A ligação até um pai em outra coluna leva a cor do ramo, que é a coluna mais à direita.</summary>
    public static string CorDaColuna(int coluna) => CoresDasColunas[Math.Abs(coluna) % CoresDasColunas.Count];

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Linha is not { } linha) return;
        var altura = ActualHeight;
        var meio = altura / 2;
        double X(int coluna) => Math.Min(ActualWidth - 5, 8 + coluna * 10);
        Brush Cor(int coluna) => TryFindResource(CorDaColuna(coluna)) as Brush ?? Brushes.Gray;

        foreach (var ligacao in linha.Continuacoes)
            drawingContext.DrawLine(new Pen(Cor(ligacao.Para), 1.2), new Point(X(ligacao.De), 0), new Point(X(ligacao.Para), altura));
        var ponto = new Point(X(linha.Coluna), meio);
        var propria = Cor(linha.Coluna);
        if (linha.TemEntrada) drawingContext.DrawLine(new Pen(propria, 1.4), new Point(ponto.X, 0), ponto);
        foreach (var pai in linha.Pais)
            drawingContext.DrawLine(new Pen(Cor(Math.Max(pai, linha.Coluna)), 1.4), ponto, new Point(X(pai), altura));
        if (linha.PaisOcultos && linha.Pais.Count == 0)
            drawingContext.DrawLine(new Pen(propria, 1) { DashStyle = DashStyles.Dot }, ponto, new Point(ponto.X, altura));
        var raio = linha.Merge ? 4.5 : 3;
        drawingContext.DrawEllipse(propria, null, ponto, raio, raio);
    }
}
