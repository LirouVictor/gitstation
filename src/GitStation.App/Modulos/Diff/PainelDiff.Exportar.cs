using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using GitStation.Core.Diff;
using Microsoft.Win32;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    string? _editorExterno;

    async void AoCopiarPatch(object sender, RoutedEventArgs e)
    {
        if (_arquivo is not { } arquivo || _modelo is not { Motivo: SemTexto.Nao } modelo) return;
        if (_servico is null) return;
        var carga = _carga;
        var patch = await _servico.ObterPatchAsync(_repo, arquivo, modelo, _escopoLocal, _revisoes);
        if (_carga != carga) return;
        if (!patch.EhOk)
        {
            await new DialogosDiff(Window.GetWindow(this)).MostrarErroAsync(patch.Erro);
            return;
        }
        try { Clipboard.SetText(patch.Valor); }
        catch (ExternalException ex) { await new DialogosDiff(Window.GetWindow(this)).InformarAsync("Falha ao copiar patch", ex.Message); }
    }

    async void AoAbrirExterno(object sender, RoutedEventArgs e)
    {
        if (_arquivo is null) return;
        var caminho = Path.Combine(_repo, _arquivo.Caminho);
        var numero = Math.Max(1, Direito.Linhas.Em(EditorDir.TextArea.Caret.Line)?.Numero ?? 1);
        if (_editorExterno is null)
        {
            var dialogo = new OpenFileDialog { Title = "Escolher VS Code ou Notepad++", Filter = "Editores compatíveis|Code.exe;notepad++.exe" };
            if (dialogo.ShowDialog(Window.GetWindow(this)) != true) return;
            _editorExterno = dialogo.FileName;
        }
        var inicio = new ProcessStartInfo(_editorExterno) { UseShellExecute = false };
        if (Path.GetFileName(_editorExterno).Equals("Code.exe", StringComparison.OrdinalIgnoreCase))
        {
            inicio.ArgumentList.Add("--goto");
            inicio.ArgumentList.Add($"{caminho}:{numero}");
        }
        else
        {
            inicio.ArgumentList.Add($"-n{numero}");
            inicio.ArgumentList.Add(caminho);
        }
        try { Process.Start(inicio)?.Dispose(); }
        catch (Win32Exception ex)
        {
            _editorExterno = null;
            await new DialogosDiff(Window.GetWindow(this)).InformarAsync("Falha ao abrir o editor", ex.Message);
        }
    }
}
