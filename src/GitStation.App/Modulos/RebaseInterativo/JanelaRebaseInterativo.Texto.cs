using System.Windows;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>Aba "Texto do plano": o arquivo do rebase para editar à mão. Só volta para a lista com o texto certo.</summary>
public partial class JanelaRebaseInterativo
{
    int _linhaDoErro;

    internal bool NaAbaDeTexto => PainelDoTexto.Visibility == Visibility.Visible;

    void AoAbaTexto(object sender, RoutedEventArgs e)
    {
        if (NaAbaDeTexto || _editor is null)
        {
            AbaTexto.IsChecked = NaAbaDeTexto;
            return;
        }
        GravarMensagem();
        DefinirDiffAmpliado(false);
        TextoDoPlano.Text = _editor.Texto;
        ErroDoTexto.Visibility = Visibility.Collapsed;
        MostrarAba(texto: true);
        TextoDoPlano.Focus();
    }

    void AoAbaLista(object sender, RoutedEventArgs e)
    {
        if (!NaAbaDeTexto)
        {
            AbaLista.IsChecked = true;
            return;
        }
        VoltarDoTexto();
    }

    /// <summary>Aplica o texto ao plano. Com erro, fica na aba e aponta a linha. Verdadeiro se voltou para a lista.</summary>
    internal bool VoltarDoTexto()
    {
        if (!NaAbaDeTexto || _editor is null) return true;
        var leitura = _editor.AplicarTexto(TextoDoPlano.Text);
        if (!leitura.EhOk)
        {
            var erro = leitura.Erro!;
            _linhaDoErro = erro.Linha;
            MensagemDoErroDoTexto.Text = erro.Linha > 0 ? Textos.Formatar("RebaseErroNaLinha", erro.Linha, erro.Mensagem) : erro.Mensagem;
            IrParaLinha.Visibility = erro.Linha > 0 ? Visibility.Visible : Visibility.Collapsed;
            ErroDoTexto.Visibility = Visibility.Visible;
            AbaLista.IsChecked = false;
            AbaTexto.IsChecked = true;
            return false;
        }
        MostrarAba(texto: false);
        AtualizarPlano(null);
        return true;
    }

    void MostrarAba(bool texto)
    {
        AbaTexto.IsChecked = texto;
        AbaLista.IsChecked = !texto;
        PainelDoTexto.Visibility = texto ? Visibility.Visible : Visibility.Collapsed;
        PainelDaLista.Visibility = texto ? Visibility.Collapsed : Visibility.Visible;
        PainelComoFica.Visibility = texto ? Visibility.Collapsed : Visibility.Visible;
        foreach (var controle in new UIElement[] { BotoesDeAcao, Subir, Descer, Desfazer, Refazer }) controle.IsEnabled = !texto;
        if (!texto) AtualizarSelecao();
    }

    void AoIrParaLinha(object sender, RoutedEventArgs e)
    {
        var indice = Math.Clamp(_linhaDoErro - 1, 0, Math.Max(TextoDoPlano.LineCount - 1, 0));
        var inicio = TextoDoPlano.GetCharacterIndexFromLineIndex(indice);
        TextoDoPlano.Focus();
        if (inicio < 0) return;
        TextoDoPlano.Select(inicio, TextoDoPlano.GetLineLength(indice));
        TextoDoPlano.ScrollToLine(indice);
    }
}
