using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    void AoAbrirLeitor(object sender, RoutedEventArgs e)
    {
        if (_vista is not { } vista || _arquivo is null) return;
        var leitor = new Window { Title = $"Leitor de mudanças · {_arquivo.Caminho}", Owner = Window.GetWindow(this),
            Width = 720, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        Controles.CabeNaTela.Ligar(leitor);
        var texto = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var anterior = new Button { Content = "Anterior (Shift+F7)" };
        var proximo = new Button { Content = "Próxima (F7)" };
        var fechar = new Button { Content = "Fechar", IsCancel = true };
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Children = { anterior, proximo, fechar } };
        DockPanel.SetDock(botoes, Dock.Bottom);
        leitor.Content = new DockPanel { Margin = new Thickness(12), Children = { botoes, texto } };
        var indice = Math.Max(0, _atual);
        void Mostrar(int passo)
        {
            indice = Math.Clamp(indice + passo, 0, Math.Max(0, vista.Blocos.Count - 1));
            texto.Text = LeituraDoDiff.Descrever(vista, indice);
            AutomationProperties.SetName(texto, vista.Blocos.Count == 0 ? "Sem mudanças" : $"Mudança {indice + 1} de {vista.Blocos.Count}");
            texto.Select(0, 0);
            texto.ScrollToHome();
            anterior.IsEnabled = indice > 0;
            proximo.IsEnabled = indice + 1 < vista.Blocos.Count;
            texto.Focus();
        }
        anterior.Click += (_, _) => Mostrar(-1);
        proximo.Click += (_, _) => Mostrar(1);
        leitor.PreviewKeyDown += (_, tecla) =>
        {
            if (tecla.Key != Key.F7) return;
            Mostrar(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            tecla.Handled = true;
        };
        leitor.Loaded += (_, _) => Mostrar(0);
        leitor.ShowDialog();
    }
}
