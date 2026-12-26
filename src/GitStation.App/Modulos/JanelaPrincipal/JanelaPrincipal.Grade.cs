using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GitStation.App.Controles;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Grade de projetos: clique nas linhas, cores de linha, contorno e medidas para a Saída.</summary>
public partial class JanelaPrincipal
{
    void AoRedimensionarContornoDaGrade(object sender, SizeChangedEventArgs e)
    {
        var camadas = (Grid)sender;
        var raio = ContornoDaGrade.CornerRadius.TopLeft;
        camadas.Clip = new RectangleGeometry(new Rect(e.NewSize), raio, raio);
    }

    void AoMarcarTodos(object sender, RoutedEventArgs e)
    {
        _modelo.Grade.MarcarVisiveis(_modelo.Grade.TodosMarcados != true);
        ((CheckBox)sender).GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    // Clique na linha marca ou desmarca; a caixa cuida de si mesma.
    void AoClicarNaGrade(object sender, MouseButtonEventArgs e)
    {
        _arrastePreparado = null;
        if (e.OriginalSource is not DependencyObject origem || Ancestral<DataGridColumnHeader>(origem) is not null) return;
        // Qualquer clique numa linha (caixa, menu, a própria linha) a torna a atual: a anterior não fica para trás.
        if (Ancestral<DataGridRow>(origem) is { Item: ItemDeProjeto atual }) Grade.SelectedItem = atual;
        // A etiqueta das worktrees troca o estado aqui, no túnel: no MouseDown a grade pega a captura do mouse (seleção por
        // arraste) depois do ToggleButton, que perde o IsPressed e não dá o clique.
        if (Ancestral<ToggleButton>(origem) is { DataContext: ItemDeProjeto { TemWorktrees: true } principal } alternador
            && alternador.Style == FindResource("AlternadorDeWorktrees"))
        {
            principal.WorktreesExpandidas = !principal.WorktreesExpandidas;
            e.Handled = true;
            return;
        }
        if (Ancestral<ButtonBase>(origem) is not null) return;
        if (Ancestral<DataGridRow>(origem) is { Item: ItemDeProjeto item })
        {
            item.Marcado = !item.Marcado;
            e.Handled = true;
        }
    }

    static T? Ancestral<T>(DependencyObject origem) where T : DependencyObject
    {
        for (var atual = origem; atual is not null; atual = atual is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(atual) : LogicalTreeHelper.GetParent(atual))
            if (atual is T achado) return achado;
        return null;
    }

    // As cores de linha entram por cima do estilo da grade do design system, sem copiar o template dele.
    void PrepararLinhasDaGrade()
    {
        var estilo = new Style(typeof(DataGridRow), Grade.RowStyle);
        // A linha atual (clique, clique direito, teclado) não pinta o fundo: no estilo base ela é GradeSel, o mesmo das marcadas, e
        // uma linha desmarcada parecia marcada e ficava assim depois de marcar outras. O teclado mostra a linha pelo contorno de foco;
        // o hover volta depois da seleção, e atenção e marcada vêm por último e prevalecem.
        estilo.Setters.Add(new Setter(FocusVisualStyleProperty, FindResource("Foco.Contorno")));
        var selecionada = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
        selecionada.Setters.Add(new Setter(BackgroundProperty, System.Windows.Media.Brushes.Transparent));
        estilo.Triggers.Add(selecionada);
        var mouse = new Trigger { Property = IsMouseOverProperty, Value = true };
        mouse.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("Tema.GradeHover")));
        estilo.Triggers.Add(mouse);
        estilo.Triggers.Add(Gatilho(nameof(ItemDeProjeto.RequerAtencao), "Fundo.Alterado"));
        estilo.Triggers.Add(Gatilho(nameof(ItemDeProjeto.Marcado), "Tema.GradeSel"));
        Grade.RowStyle = estilo;
    }

    // Passa à Saída a altura real do cabeçalho (mais as bordas da grade) e de uma linha, para a grade não cortar a última.
    void MedirGrade()
    {
        if (Visuais.Descendentes(Grade).OfType<DataGridColumnHeadersPresenter>().FirstOrDefault() is not { ActualHeight: > 0 } cabecalho) return;
        var bordas = Grade.BorderThickness.Top + Grade.BorderThickness.Bottom;
        _modelo.Saida.AlturaDoCabecalho = cabecalho.ActualHeight + bordas;
        // Pelo item, não pelo índice: agrupada, o índice 0 do gerador é o grupo, não a linha.
        if (Grade.Items.Count > 0 && Grade.ItemContainerGenerator.ContainerFromItem(Grade.Items[0]) is DataGridRow { ActualHeight: > 0 } linha)
            _modelo.Saida.AlturaDaLinha = linha.ActualHeight;
    }

    static DataTrigger Gatilho(string propriedade, string recurso)
    {
        var gatilho = new DataTrigger { Binding = new System.Windows.Data.Binding(propriedade), Value = true };
        gatilho.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension(recurso)));
        return gatilho;
    }
}
