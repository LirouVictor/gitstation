using System.Windows;
using GitStation.App.Controles;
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
        VoltarDoTextoAsync().SemEsperar();
    }

    /// <summary>
    /// Aplica o texto ao plano. Com erro, fica na aba e aponta a linha. Verdadeiro se voltou para a lista. Hash, branch ou
    /// tag que não é da branch é procurado no git: um commit de outra branch ou tag entra no plano como pick.
    /// </summary>
    internal async Task<bool> VoltarDoTextoAsync()
    {
        if (!NaAbaDeTexto || _editor is null) return true;
        if (_lendoTexto) return false;
        _lendoTexto = true;
        AbaLista.IsEnabled = false;
        try
        {
            var leitura = await _editor.AplicarTextoAsync(TextoDoPlano.Text, ResolverCommitAsync);
            if (!leitura.EhOk)
            {
                MostrarErroDoTexto(leitura.Erro!);
                return false;
            }
            MostrarAba(texto: false);
            AtualizarPlano(null);
            return true;
        }
        finally
        {
            _lendoTexto = false;
            AbaLista.IsEnabled = true;
        }
    }

    bool _lendoTexto;

    void MostrarErroDoTexto(Core.Operacoes.RebaseInterativo.ErroNoTexto erro)
    {
        _linhaDoErro = erro.Linha;
        MensagemDoErroDoTexto.Text = erro.Linha > 0 ? Textos.Formatar("RebaseErroNaLinha", erro.Linha, erro.Mensagem) : erro.Mensagem;
        IrParaLinha.Visibility = erro.Linha > 0 ? Visibility.Visible : Visibility.Collapsed;
        ErroDoTexto.Visibility = Visibility.Visible;
        AbaLista.IsChecked = false;
        AbaTexto.IsChecked = true;
    }

    void MostrarAba(bool texto)
    {
        AbaTexto.IsChecked = texto;
        AbaLista.IsChecked = !texto;
        PainelDoTexto.Visibility = texto ? Visibility.Visible : Visibility.Collapsed;
        PainelDaLista.Visibility = texto ? Visibility.Collapsed : Visibility.Visible;
        PainelComoFica.Visibility = texto ? Visibility.Collapsed : Visibility.Visible;
        foreach (var controle in new UIElement[] { BotoesDeAcao, InserirCommit, Subir, Descer, Desfazer, Refazer }) controle.IsEnabled = !texto;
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
