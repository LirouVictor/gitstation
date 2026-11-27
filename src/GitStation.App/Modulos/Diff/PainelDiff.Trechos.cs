using System.Windows;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    async void AoAplicarTrecho(object sender, RoutedEventArgs e)
    {
        if (!PermiteEditar || _arquivo is not { } arquivo || _modelo is not { } modelo || _vista is not { } vista || _servico is null) return;
        var acao = sender == DescartarTrecho ? AcaoTrecho.Descartar :
            _escopoLocal == EscopoDoDiff.Staging ? AcaoTrecho.Retirar : AcaoTrecho.Adicionar;
        var painel = EditorEsq.SelectionLength > 0 && EditorDir.SelectionLength == 0 ? EditorEsq : EditorDir;
        int inicio, fim;
        if (painel.SelectionLength > 0)
        {
            inicio = painel.Document.GetLineByOffset(painel.SelectionStart).LineNumber - 1;
            fim = painel.Document.GetLineByOffset(painel.SelectionStart + painel.SelectionLength - 1).LineNumber;
        }
        else
        {
            if (_atual < 0 || _atual >= vista.Blocos.Count) return;
            var bloco = vista.Blocos[_atual];
            inicio = bloco.DRow;
            fim = inicio + Math.Max(bloco.ERows, bloco.DRows);
        }

        HashSet<int> Numeros(IReadOnlyList<LinhaVista> linhas) =>
            linhas.Skip(inicio).Take(fim - inicio).Where(l => l.Numero > 0 && l.Tipo != TipoLinha.Igual).Select(l => l.Numero).ToHashSet();
        var esquerda = Numeros(vista.Esq);
        var direita = Numeros(vista.Dir);
        if (esquerda.Count + direita.Count == 0) return;
        var dialogos = new DialogosDiff(Window.GetWindow(this));
        AcoesTrecho.IsEnabled = false;
        try
        {
            if (acao == AcaoTrecho.Descartar && !await dialogos.ConfirmarAsync(new("Descartar trecho",
                $"Perder as alterações selecionadas de {arquivo.Caminho} na área de trabalho?", []))) return;
            var resultado = await _servico.AplicarTrechoAsync(_repo, arquivo, modelo, acao, esquerda, direita);
            if (!resultado.EhOk) await dialogos.MostrarErroAsync(resultado.Erro);
            else AlterouArquivo?.Invoke();
        }
        finally { AcoesTrecho.IsEnabled = true; }
    }
}
