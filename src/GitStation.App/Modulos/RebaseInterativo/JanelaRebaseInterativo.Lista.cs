using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Operacoes.RebaseInterativo;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>Lista do plano: letras das ações, Alt+setas, arrastar para reordenar, menu do botão direito e Ctrl+Z/Ctrl+Y.</summary>
public partial class JanelaRebaseInterativo
{
    const string FormatoDoArraste = "GitStation.RebaseInterativo.Linhas";
    Point? _inicioDoArraste;
    LinhaDoPlano? _cliqueEmSelecionada;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // Nas caixas de texto, Ctrl+Z desfaz a digitação; fora delas, o plano.
        if (e.Handled || _emExecucao || _editor is null || Keyboard.FocusedElement is TextBox || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.Z) _editor.Desfazer();
        else if (e.Key == Key.Y) _editor.Refazer();
        else return;
        e.Handled = true;
    }

    void AoTeclaNaLista(object sender, KeyEventArgs e)
    {
        if (_editor is null) return;
        if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Up or Key.Down)
        {
            Mover(e.SystemKey == Key.Up ? -1 : 1);
            FocarSelecionada();
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Delete)
        {
            RemoverOuDescartar();
            e.Handled = true;
        }
        else if (AcaoVisual.Todas.FirstOrDefault(a => a.Tecla == e.Key) is { } acao)
        {
            AplicarAcao(acao.Acao);
            if (acao.Acao is not AcaoDoPasso.Exec) FocarSelecionada();
            e.Handled = true;
        }
    }

    /// <summary>Delete tira exec, break e commit de fora do plano; nos commits da branch, marca Descartar (eles nunca somem da lista).</summary>
    internal void RemoverOuDescartar()
    {
        var selecionadas = Selecionadas();
        if (selecionadas.All(i => _editor!.PodeRemover(_linhas[i].Passo))) _editor!.Remover(selecionadas);
        else _editor!.DefinirAcao(selecionadas, AcaoDoPasso.Drop);
    }

    void FocarSelecionada()
    {
        if (Lista.SelectedItem is { } item && Lista.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container) container.Focus();
    }

    void AoApertarNaLista(object sender, MouseButtonEventArgs e)
    {
        _inicioDoArraste = null;
        _cliqueEmSelecionada = null;
        if (LinhaEm(e.OriginalSource) is not { } linha) return;
        _inicioDoArraste = e.GetPosition(Lista);
        // Clicar numa linha de uma seleção múltipla e arrastar leva o bloco todo; sem arrastar, fica só ela (no soltar do botão).
        if (Lista.SelectedItems.Count > 1 && Lista.SelectedItems.Contains(linha) && Keyboard.Modifiers == ModifierKeys.None)
        {
            _cliqueEmSelecionada = linha;
            e.Handled = true;
        }
    }

    void AoSoltarBotaoNaLista(object sender, MouseButtonEventArgs e)
    {
        if (_cliqueEmSelecionada is { } linha) Lista.SelectedItem = linha;
        _cliqueEmSelecionada = null;
        _inicioDoArraste = null;
    }

    void AoArrastarNaLista(object sender, MouseEventArgs e)
    {
        if (_inicioDoArraste is not { } inicio || e.LeftButton != MouseButtonState.Pressed || Lista.SelectedItems.Count == 0) return;
        var distancia = e.GetPosition(Lista) - inicio;
        if (Math.Abs(distancia.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(distancia.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _inicioDoArraste = null;
        _cliqueEmSelecionada = null;
        DragDrop.DoDragDrop(Lista, new DataObject(FormatoDoArraste, Selecionadas()), DragDropEffects.Move);
    }

    void AoPassarArrastando(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(FormatoDoArraste) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    void AoSoltar(object sender, DragEventArgs e)
    {
        if (_editor is null || e.Data.GetData(FormatoDoArraste) is not List<int> posicoes) return;
        var destino = _linhas.Count;
        if (LinhaEm(e.OriginalSource) is { } linha && Lista.ItemContainerGenerator.ContainerFromItem(linha) is ListBoxItem container)
            destino = linha.Posicao + (e.GetPosition(container).Y > container.ActualHeight / 2 ? 1 : 0);
        AtualizarPlano(_editor.MoverPara(posicoes, destino));
        e.Handled = true;
    }

    static LinhaDoPlano? LinhaEm(object origem)
    {
        for (var no = origem as DependencyObject; no is not null; no = no is Visual ? VisualTreeHelper.GetParent(no) : LogicalTreeHelper.GetParent(no))
            if (no is ListBoxItem { DataContext: LinhaDoPlano linha }) return linha;
        return null;
    }

    void AoAbrirMenuDaLista(object sender, ContextMenuEventArgs e)
    {
        if (_editor is null || Selecionadas() is not { Count: > 0 } selecionadas)
        {
            e.Handled = true;
            return;
        }
        var menu = Lista.ContextMenu!;
        menu.Items.Clear();
        var temCommit = selecionadas.Any(i => _linhas[i].EhCommit);
        foreach (var acao in AcaoVisual.Todas.Where(a => temCommit || a.Acao is AcaoDoPasso.Exec or AcaoDoPasso.Break))
            menu.Items.Add(Item(acao.Acao is AcaoDoPasso.Exec or AcaoDoPasso.Break ? Textos.Formatar("RebaseInserirDepois", acao.Rotulo) : acao.Rotulo,
                acao.Letra, () => AplicarAcao(acao.Acao)));
        menu.Items.Add(Item(Textos.Ler("RebaseInserirCommit"), "", () => InserirCommitAsync().SemEsperar()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Textos.Ler("RebaseSubir"), "Alt+↑", () => Mover(-1), Subir.IsEnabled));
        menu.Items.Add(Item(Textos.Ler("RebaseDescer"), "Alt+↓", () => Mover(1), Descer.IsEnabled));
        if (selecionadas.All(i => _editor.PodeRemover(_linhas[i].Passo)))
            menu.Items.Add(Item(Textos.Ler("RebaseRemoverPasso"), "Del", () => _editor.Remover(selecionadas)));
    }

    static MenuItem Item(string texto, string atalho, Action acao, bool habilitado = true)
    {
        var item = new MenuItem { Header = texto, InputGestureText = atalho, IsEnabled = habilitado };
        item.Click += (_, _) => acao();
        return item;
    }
}
