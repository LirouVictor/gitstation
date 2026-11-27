using System.Windows;
using System.Windows.Controls;
using GitStation.Core.Diff;
using ICSharpCode.AvalonEdit;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    void AoEditarPasta(object sender, RoutedEventArgs e)
    {
        if (!PermiteEditar || _escopoLocal == EscopoDoDiff.Staging || _arquivo is not { } arquivo || _modelo?.Direita is not { } original) return;
        var janela = new Window { Title = $"Editar {arquivo.Caminho}", Owner = Window.GetWindow(this),
            Width = 900, Height = 600, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        Controles.CabeNaTela.Ligar(janela);
        var editor = new TextEditor { Text = EdicaoDaPasta.Texto(original), ShowLineNumbers = true, FontFamily = EditorDir.FontFamily };
        var salvar = new Button { Content = "Salvar", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(6) };
        var grade = new DockPanel();
        DockPanel.SetDock(salvar, Dock.Bottom);
        grade.Children.Add(salvar);
        grade.Children.Add(editor);
        janela.Content = grade;
        bool gravando = false;
        janela.Closing += (_, args) => args.Cancel = gravando;
        salvar.Click += async (_, _) =>
        {
            gravando = true;
            grade.IsEnabled = false;
            var resultado = await EdicaoDaPasta.SalvarAsync(_repo, arquivo.Caminho, original, editor.Text);
            gravando = false;
            grade.IsEnabled = true;
            if (!resultado.EhOk) await new DialogosDiff(janela).MostrarErroAsync(resultado.Erro);
            else janela.DialogResult = true;
        };
        if (janela.ShowDialog() == true) AlterouArquivo?.Invoke();
    }
}
