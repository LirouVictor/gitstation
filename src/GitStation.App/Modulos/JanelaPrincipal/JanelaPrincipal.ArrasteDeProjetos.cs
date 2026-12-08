using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Controles;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaPrincipal
{
    const string FormatoArrasteDeProjeto = "GitStation.PosicaoDoProjeto";
    (ItemDeProjeto Item, Point Origem)? _arrastePreparado;
    ItemDeProjeto? _projetoArrastado;
    Point? _posicaoDoArraste;
    LinhaDeInsercao? _linhaDeInsercao;

    void AoPrepararArrasteDeProjeto(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ItemDeProjeto item } || Grade.Items.Count < 2) return;
        _arrastePreparado = (item, e.GetPosition(Grade));
        e.Handled = true;
    }

    void AoMoverMouseNaGrade(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) _arrastePreparado = null;
        if (_arrastePreparado is not { } arraste) return;
        var deslocamento = e.GetPosition(Grade) - arraste.Origem;
        if (Math.Abs(deslocamento.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(deslocamento.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _arrastePreparado = null;
        _projetoArrastado = arraste.Item;
        var camada = AdornerLayer.GetAdornerLayer(Grade);
        var cor = (Brush)Grade.FindResource("Tema.Destaque");
        var linha = new LinhaDeInsercao(Grade, cor) { IsHitTestVisible = false };
        _linhaDeInsercao = linha;
        camada?.Add(linha);
        var rolagem = Visuais.Descendentes(Grade).OfType<ScrollViewer>().FirstOrDefault();
        var area = rolagem is null ? null : Visuais.Descendentes(rolagem).OfType<ScrollContentPresenter>().FirstOrDefault();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
        if (rolagem is not null && area is not null)
        {
            timer.Tick += (_, _) => RolarDuranteArraste(rolagem, area);
            timer.Start();
        }
        try { DragDrop.DoDragDrop(Grade, new DataObject(FormatoArrasteDeProjeto, true), DragDropEffects.Move); }
        finally
        {
            timer.Stop();
            camada?.Remove(linha);
            _linhaDeInsercao = null;
            _projetoArrastado = null;
            _posicaoDoArraste = null;
        }
    }

    void RolarDuranteArraste(ScrollViewer rolagem, ScrollContentPresenter area)
    {
        if (_posicaoDoArraste is not { } posicao || _linhaDeInsercao is null) return;
        var ponto = Grade.TranslatePoint(posicao, area);
        if (ponto.X < 0 || ponto.X > area.ActualWidth || ponto.Y < 0 || ponto.Y > area.ActualHeight) return;
        const double borda = 22;
        if (ponto.Y < borda && rolagem.VerticalOffset > 0) rolagem.LineUp();
        else if (ponto.Y > area.ActualHeight - borda && rolagem.VerticalOffset < rolagem.ScrollableHeight) rolagem.LineDown();
        else return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => AtualizarDestinoDoArraste());
    }

    (ItemDeProjeto Item, bool Depois, double Y)? DestinoDoArraste(Point ponto)
    {
        if (Grade.InputHitTest(ponto) is not DependencyObject alvo
            || Ancestral<DataGridRow>(alvo) is not { Item: ItemDeProjeto item } linha || item == _projetoArrastado) return null;
        // Agrupada, a posição só muda dentro do grupo: soltar em outro grupo não teria efeito visível.
        if (_modelo.Grade.Agrupar && item.Grupo != _projetoArrastado?.Grupo) return null;
        var topo = linha.TranslatePoint(new Point(), Grade).Y;
        var depois = ponto.Y >= topo + linha.ActualHeight / 2;
        return (item, depois, depois ? topo + linha.ActualHeight : topo);
    }

    bool AtualizarDestinoDoArraste()
    {
        var destino = _posicaoDoArraste is { } ponto ? DestinoDoArraste(ponto) : null;
        _linhaDeInsercao?.Mostrar(destino?.Y);
        return destino is not null;
    }

    void AoArrastarNaGrade(object sender, DragEventArgs e)
    {
        if (_projetoArrastado is null || !e.Data.GetDataPresent(FormatoArrasteDeProjeto)) return;
        _posicaoDoArraste = e.GetPosition(Grade);
        e.Effects = AtualizarDestinoDoArraste() ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    void AoSairDaGradeComArraste(object sender, DragEventArgs e)
    {
        _posicaoDoArraste = null;
        _linhaDeInsercao?.Mostrar(null);
    }

    void AoSoltarProjeto(object sender, DragEventArgs e)
    {
        if (_projetoArrastado is not { } origem || !e.Data.GetDataPresent(FormatoArrasteDeProjeto)) return;
        e.Effects = DestinoDoArraste(e.GetPosition(Grade)) is { } destino && _modelo.Grade.MoverProjeto(origem, destino.Item, destino.Depois)
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Linha de 2 px onde o item vai cair. <paramref name="recuo"/> afasta as pontas das bordas (na lateral, dos cantos arredondados).</summary>
    sealed class LinhaDeInsercao(FrameworkElement alvo, Brush cor, double recuo = 2) : Adorner(alvo)
    {
        double? _y;

        internal void Mostrar(double? y)
        {
            if (_y == y) return;
            _y = y;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext desenho)
        {
            if (_y is not { } y) return;
            desenho.DrawRoundedRectangle(cor, null, new Rect(recuo, Math.Clamp(y - 1, 0, Math.Max(0, alvo.ActualHeight - 2)), Math.Max(0, alvo.ActualWidth - 2 * recuo), 2), 1, 1);
        }
    }
}
