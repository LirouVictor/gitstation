using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Ordem dos grupos na lateral: arrastar um grupo para cima ou para baixo, com a mesma linha de inserção do arraste de projetos,
/// ou "Mover para cima/baixo" no menu do botão direito (que a tecla de menu também abre). O clique continua marcando o grupo:
/// o arraste só começa depois da distância mínima do sistema.
/// </summary>
public partial class JanelaPrincipal
{
    const string FormatoArrasteDeGrupo = "GitStation.PosicaoDoGrupo";
    (ItemDeGrupo Grupo, Point Origem)? _arrasteDeGrupoPreparado;
    ItemDeGrupo? _grupoArrastado;
    LinhaDeInsercao? _linhaDosGrupos;
    bool _ignorarCliqueDoGrupo;

    // O mesmo recuo do conteúdo da linha do grupo: a linha não passa pelos cantos arredondados do grupo marcado.
    const double RecuoDaLinha = 8;

    static ItemDeGrupo? GrupoSob(object? origem) =>
        origem is DependencyObject alvo && Ancestral<ItemClicavel>(alvo) is { DataContext: ItemDeGrupo grupo } ? grupo : null;

    void AoPrepararArrasteDeGrupo(object sender, MouseButtonEventArgs e)
    {
        _ignorarCliqueDoGrupo = false;
        _arrasteDeGrupoPreparado = GrupoSob(e.OriginalSource) is { } grupo && BarraLateralViewModel.Movel(grupo)
            && _modelo.BarraLateral.Grupos.Count(BarraLateralViewModel.Movel) > 1
            ? (grupo, e.GetPosition(ListaDeGrupos)) : null;
    }

    void AoMoverMouseNosGrupos(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) _arrasteDeGrupoPreparado = null;
        if (_arrasteDeGrupoPreparado is not { } arraste) return;
        var deslocamento = e.GetPosition(ListaDeGrupos) - arraste.Origem;
        if (Math.Abs(deslocamento.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(deslocamento.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _arrasteDeGrupoPreparado = null;
        _grupoArrastado = arraste.Grupo;
        // Soltar o botão depois do arraste não é um clique: sem isto, o grupo arrastado ficaria marcado.
        _ignorarCliqueDoGrupo = true;
        var camada = AdornerLayer.GetAdornerLayer(ListaDeGrupos);
        var linha = new LinhaDeInsercao(ListaDeGrupos, (Brush)ListaDeGrupos.FindResource("Tema.Destaque"), RecuoDaLinha) { IsHitTestVisible = false };
        _linhaDosGrupos = linha;
        camada?.Add(linha);
        try { DragDrop.DoDragDrop(ListaDeGrupos, new DataObject(FormatoArrasteDeGrupo, true), DragDropEffects.Move); }
        finally
        {
            camada?.Remove(linha);
            _linhaDosGrupos = null;
            _grupoArrastado = null;
            // Depois que o soltar do botão (se vier) já passou: Enter no grupo volta a marcar.
            Dispatcher.BeginInvoke(() => _ignorarCliqueDoGrupo = false, System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>Onde o grupo arrastado cairia; nulo fora de um grupo móvel ou quando a ordem não mudaria.</summary>
    internal (ItemDeGrupo Alvo, bool Depois, double Y)? DestinoDoGrupo(ItemDeGrupo origem, Point ponto)
    {
        if (ListaDeGrupos.InputHitTest(ponto) is not DependencyObject sob || Ancestral<ItemClicavel>(sob) is not { DataContext: ItemDeGrupo alvo } linha
            || alvo == origem || !BarraLateralViewModel.Movel(alvo)) return null;
        var topo = linha.TranslatePoint(new Point(), ListaDeGrupos).Y;
        var depois = ponto.Y >= topo + linha.ActualHeight / 2;
        // Logo antes do vizinho de baixo ou logo depois do de cima é onde ele já está.
        if (_modelo.BarraLateral.Vizinho(origem, depois ? -1 : 1) == alvo) return null;
        return (alvo, depois, depois ? topo + linha.ActualHeight : topo);
    }

    /// <summary>Para a galeria: mostra a linha de inserção como no arraste de <paramref name="origem"/> até <paramref name="ponto"/>.</summary>
    internal Action? MostrarDestinoDeExemplo(ItemDeGrupo origem, Point ponto)
    {
        if (DestinoDoGrupo(origem, ponto) is not { } destino || AdornerLayer.GetAdornerLayer(ListaDeGrupos) is not { } camada) return null;
        var linha = new LinhaDeInsercao(ListaDeGrupos, (Brush)ListaDeGrupos.FindResource("Tema.Destaque"), RecuoDaLinha) { IsHitTestVisible = false };
        camada.Add(linha);
        linha.Mostrar(destino.Y);
        return () => camada.Remove(linha);
    }

    void AoArrastarNosGrupos(object sender, DragEventArgs e)
    {
        if (_grupoArrastado is not { } origem || !e.Data.GetDataPresent(FormatoArrasteDeGrupo)) return;
        var destino = DestinoDoGrupo(origem, e.GetPosition(ListaDeGrupos));
        _linhaDosGrupos?.Mostrar(destino?.Y);
        e.Effects = destino is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
    }

    void AoSairDosGruposComArraste(object sender, DragEventArgs e) => _linhaDosGrupos?.Mostrar(null);

    void AoSoltarGrupo(object sender, DragEventArgs e)
    {
        if (_grupoArrastado is not { } origem || !e.Data.GetDataPresent(FormatoArrasteDeGrupo)) return;
        e.Effects = DestinoDoGrupo(origem, e.GetPosition(ListaDeGrupos)) is { } destino
                    && _modelo.BarraLateral.MoverGrupo(origem, destino.Alvo, destino.Depois)
            ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    void AoAbrirMenuDoGrupo(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ItemClicavel { DataContext: ItemDeGrupo grupo } item || !BarraLateralViewModel.Movel(grupo))
        {
            e.Handled = true;
            return;
        }

        item.ContextMenu = MenuDoGrupo(grupo);
    }

    /// <summary>O mesmo menu do botão direito, para a galeria e os testes.</summary>
    internal System.Windows.Controls.ContextMenu MenuDoGrupo(ItemDeGrupo grupo)
    {
        var lateral = _modelo.BarraLateral;
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Items.Add(Entrada(Textos.Ler("GrupoMoverParaCima"), "ArrowUp", () => lateral.MoverGrupo(grupo, -1),
            lateral.Vizinho(grupo, -1) is null ? Textos.Ler("GrupoJaPrimeiro") : null));
        menu.Items.Add(Entrada(Textos.Ler("GrupoMoverParaBaixo"), "ArrowDown", () => lateral.MoverGrupo(grupo, 1),
            lateral.Vizinho(grupo, 1) is null ? Textos.Ler("GrupoJaUltimo") : null));
        return menu;
    }
}
