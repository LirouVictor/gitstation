using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Abre o arquivo da pasta no VS Code ou no Notepad++, já na linha.</summary>
internal static class EditorExterno
{
    /// <summary>Devolve o editor usado (para lembrar), ou nulo se o usuário cancelou ou o editor não abriu.</summary>
    internal static string? Abrir(Window? dona, string caminho, int linha, string? editor)
    {
        if (string.IsNullOrEmpty(editor) || !File.Exists(editor))
        {
            var dialogo = new OpenFileDialog { Title = "Escolher VS Code ou Notepad++", Filter = "Editores compatíveis|Code.exe;notepad++.exe" };
            if (dialogo.ShowDialog(dona) != true) return null;
            editor = dialogo.FileName;
        }
        var inicio = new ProcessStartInfo(editor) { UseShellExecute = false };
        if (Path.GetFileName(editor).Equals("Code.exe", StringComparison.OrdinalIgnoreCase))
        {
            inicio.ArgumentList.Add("--goto");
            inicio.ArgumentList.Add($"{caminho}:{Math.Max(1, linha)}");
        }
        else
        {
            inicio.ArgumentList.Add($"-n{Math.Max(1, linha)}");
            inicio.ArgumentList.Add(caminho);
        }
        try
        {
            Process.Start(inicio)?.Dispose();
            return editor;
        }
        catch (Win32Exception ex)
        {
            _ = new DialogosDiff(dona).InformarAsync("Falha ao abrir o editor", ex.Message);
            return null;
        }
    }
}
