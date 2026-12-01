using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using GitStation.Core.Busca;

namespace GitStation.App.Controles;

internal enum ParteDaSugestao { Inteira, Nome, Pasta }

/// <summary>
/// Mostra uma <see cref="Sugestao"/> com os trechos digitados em destaque (cor de destaque do tema e negrito).
/// Reconstrói só os <c>Run</c> quando o contexto muda, o que combina com a reciclagem da lista virtualizada.
/// </summary>
public sealed class TextoDestacado : TextBlock
{
    internal static readonly DependencyProperty ParteProperty = DependencyProperty.Register(
        "Parte", typeof(ParteDaSugestao), typeof(TextoDestacado),
        new PropertyMetadata(ParteDaSugestao.Inteira, (d, _) => ((TextoDestacado)d).Montar()));

    public TextoDestacado()
    {
        TextTrimming = TextTrimming.CharacterEllipsis;
        DataContextChanged += (_, _) => Montar();
    }

    void Montar()
    {
        Inlines.Clear();
        if (DataContext is not Sugestao s) return;

        var parte = (ParteDaSugestao)GetValue(ParteProperty);
        var barra = parte == ParteDaSugestao.Inteira ? -1 : s.Texto.LastIndexOf('/');
        var inicio = parte == ParteDaSugestao.Nome ? barra + 1 : 0;
        var fim = parte == ParteDaSugestao.Pasta ? Math.Max(0, barra) : s.Texto.Length;
        Visibility = parte == ParteDaSugestao.Pasta && fim == 0 ? Visibility.Collapsed : Visibility.Visible;

        var pos = inicio;
        foreach (var t in s.Destaques)
        {
            var inicioDoDestaque = Math.Max(inicio, t.Inicio);
            var fimDoDestaque = Math.Min(fim, t.Inicio + t.Tamanho);
            if (fimDoDestaque <= inicioDoDestaque) continue;
            if (inicioDoDestaque > pos) Inlines.Add(new Run(s.Texto[pos..inicioDoDestaque]));
            var run = new Run(s.Texto[inicioDoDestaque..fimDoDestaque]) { FontWeight = FontWeights.SemiBold };
            run.SetResourceReference(TextElement.ForegroundProperty, "Tema.Destaque");
            Inlines.Add(run);
            pos = fimDoDestaque;
        }

        if (pos < fim) Inlines.Add(new Run(s.Texto[pos..fim]));
    }
}
