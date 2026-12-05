using System.Windows;
using System.Windows.Media;

namespace GitStation.App.Controles;

/// <summary>
/// Barra segmentada da saúde de um grupo na lateral: limpos (verde), alterados (amarelo) e que pedem atenção (vermelho), na
/// proporção de cada um. Sem nenhum projeto lido, fica neutra. Desenha três retângulos em <c>OnRender</c>: leve na lateral, que
/// redesenha a cada leitura. As cores vêm por <c>SetResourceReference</c> e seguem o tema e as cores da lateral.
/// </summary>
public sealed class BarraDeSaude : FrameworkElement
{
    public static readonly DependencyProperty LimposProperty = Contagem(nameof(Limpos));
    public static readonly DependencyProperty AlteradosProperty = Contagem(nameof(Alterados));
    public static readonly DependencyProperty AtencaoProperty = Contagem(nameof(Atencao));
    static readonly DependencyProperty CorLimpoProperty = Cor("CorLimpo");
    static readonly DependencyProperty CorAlteradoProperty = Cor("CorAlterado");
    static readonly DependencyProperty CorAtencaoProperty = Cor("CorAtencao");
    static readonly DependencyProperty CorNeutraProperty = Cor("CorNeutra");

    public BarraDeSaude()
    {
        Height = 4;
        SetResourceReference(CorLimpoProperty, "Tema.Verde");
        SetResourceReference(CorAlteradoProperty, "Tema.Amarelo");
        SetResourceReference(CorAtencaoProperty, "Tema.Vermelho");
        SetResourceReference(CorNeutraProperty, "Tema.TextoFraco");
    }

    public int Limpos
    {
        get => (int)GetValue(LimposProperty);
        set => SetValue(LimposProperty, value);
    }

    public int Alterados
    {
        get => (int)GetValue(AlteradosProperty);
        set => SetValue(AlteradosProperty, value);
    }

    public int Atencao
    {
        get => (int)GetValue(AtencaoProperty);
        set => SetValue(AtencaoProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var area = new Rect(RenderSize);
        if (area.Width <= 0 || area.Height <= 0) return;
        var raio = area.Height / 2;
        drawingContext.PushClip(new RectangleGeometry(area, raio, raio));
        var segmentos = SegmentosDeSaude.Calcular(Limpos, Alterados, Atencao, area.Width);
        if (segmentos.Count == 0)
        {
            drawingContext.PushOpacity(0.22);
            drawingContext.DrawRectangle((Brush?)GetValue(CorNeutraProperty), null, area);
            drawingContext.Pop();
        }

        foreach (var (inicio, largura, tipo) in segmentos)
        {
            var cor = (Brush?)GetValue(tipo switch { 0 => CorLimpoProperty, 1 => CorAlteradoProperty, _ => CorAtencaoProperty });
            drawingContext.DrawRectangle(cor, null, new Rect(inicio, 0, largura, area.Height));
        }

        drawingContext.Pop();
    }

    static DependencyProperty Contagem(string nome) => DependencyProperty.Register(
        nome, typeof(int), typeof(BarraDeSaude), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    static DependencyProperty Cor(string nome) => DependencyProperty.Register(
        nome, typeof(Brush), typeof(BarraDeSaude), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}

/// <summary>Divide a largura da barra de saúde entre limpos, alterados e atenção (tipo 0, 1 e 2), na ordem, sem segmento vazio.</summary>
public static class SegmentosDeSaude
{
    /// <summary>Um respiro de 1 px entre segmentos vizinhos, para distinguir as cores. Cada segmento presente tem 2 px garantidos e
    /// divide o resto na proporção: um único projeto com problema não some numa barra de 50 limpos.</summary>
    public static IReadOnlyList<(double Inicio, double Largura, int Tipo)> Calcular(int limpos, int alterados, int atencao, double largura)
    {
        int[] contagens = [Math.Max(0, limpos), Math.Max(0, alterados), Math.Max(0, atencao)];
        var total = contagens.Sum();
        if (total == 0 || largura <= 0) return [];

        var presentes = contagens.Count(c => c > 0);
        var util = Math.Max(0, largura - (presentes - 1));
        var resto = Math.Max(0, util - (2 * presentes));
        List<(double, double, int)> segmentos = [];
        var inicio = 0.0;
        for (var tipo = 0; tipo < contagens.Length; tipo++)
        {
            if (contagens[tipo] == 0) continue;
            var parte = Math.Min(2 + (resto * contagens[tipo] / total), Math.Max(0, largura - inicio));
            segmentos.Add((inicio, parte, tipo));
            inicio += parte + 1;
        }

        return segmentos;
    }
}
