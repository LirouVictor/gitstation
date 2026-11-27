using System.Windows;
using System.Windows.Input;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff;

public partial class PainelDiff
{
    PainelTexto? _ladoDaBusca;
    bool _buscarNumero;

    internal void AbrirBusca(bool numero)
    {
        if (!BarraBusca.IsVisible) _ladoDaBusca = EditorEsq.IsKeyboardFocusWithin ? Esquerdo : Direito;
        _buscarNumero = numero;
        RotuloBusca.Text = numero ? "Ir para a linha" : "Buscar";
        BarraBusca.Visibility = Visibility.Visible;
        CampoBusca.Focus();
        CampoBusca.SelectAll();
    }

    void FecharBusca()
    {
        BarraBusca.Visibility = Visibility.Collapsed;
        if (Quebrado.IsVisible) Quebrado.Focus();
        else if (EditorUnificado.IsVisible) EditorUnificado.Focus();
        else _ladoDaBusca?.Editor.Focus();
    }

    void AoTeclarBusca(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ExecutarBusca();
        e.Handled = true;
    }

    void AoBuscar(object sender, RoutedEventArgs e) => ExecutarBusca();

    internal void ExecutarBusca()
    {
        if (_ladoDaBusca is not { } lado || _vista is null || CampoBusca.Text.Length == 0) return;
        var termo = CampoBusca.Text;
        if (_buscarNumero)
        {
            if (int.TryParse(termo, out var numero) && numero >= 1 && numero <= lado.Fonte.Count)
            {
                Revelar(lado, numero, 0, 0);
                FecharBusca();
            }
            else DefinirFicha($"Informe uma linha entre 1 e {lado.Fonte.Count}.", true);
            return;
        }
        if (EditorUnificado.IsVisible)
        {
            BuscarNaColunaUnica(termo);
            return;
        }
        var editor = lado.Editor;
        var linha = editor.Document.GetLineByOffset(editor.SelectionStart + editor.SelectionLength);
        var inicial = Math.Max(0, (lado.Linhas.Em(linha.LineNumber)?.Numero ?? 1) - 1);
        var coluna = editor.SelectionStart + editor.SelectionLength - linha.Offset;
        for (var passo = 0; passo <= lado.Fonte.Count && lado.Fonte.Count > 0; passo++)
        {
            var indice = (inicial + passo) % lado.Fonte.Count;
            var texto = lado.Fonte[indice];
            var posicao = texto.IndexOf(termo, passo == 0 ? Math.Min(coluna, texto.Length) : 0, StringComparison.OrdinalIgnoreCase);
            if (posicao < 0) continue;
            Revelar(lado, indice + 1, posicao, termo.Length);
            return;
        }
        DefinirFicha("Texto não encontrado.", true);
    }

    void BuscarNaColunaUnica(string termo)
    {
        var fim = EditorUnificado.SelectionStart + EditorUnificado.SelectionLength;
        var linha = EditorUnificado.Document.GetLineByOffset(fim);
        var inicial = linha.LineNumber - 1;
        for (var passo = 0; passo <= _unificadas.Count && _unificadas.Count > 0; passo++)
        {
            var atual = _unificadas[(inicial + passo) % _unificadas.Count];
            var origem = atual.Origem;
            var dobra = origem.Tipo == TipoLinha.Dobra;
            var lado = dobra || atual.Direita > 0 ? Direito : Esquerdo;
            var primeira = dobra ? origem.PrimeiraEscondida + 1 : origem.Numero;
            var quantidade = dobra ? origem.Escondidas : 1;
            for (var i = 0; i < quantidade; i++)
            {
                var texto = lado.Fonte[primeira + i - 1];
                int inicio = passo == 0 && !dobra ? Math.Clamp(fim - linha.Offset - 2, 0, texto.Length) : 0;
                var posicao = texto.IndexOf(termo, inicio, StringComparison.OrdinalIgnoreCase);
                if (posicao < 0) continue;
                Revelar(lado, primeira + i, posicao, termo.Length);
                return;
            }
        }
        DefinirFicha("Texto não encontrado.", true);
    }

    void Revelar(PainelTexto lado, int numero, int coluna, int tamanho)
    {
        var dobra = lado.Linhas.Itens.FirstOrDefault(l => l.Tipo == TipoLinha.Dobra &&
            numero > l.PrimeiraEscondida && numero <= l.PrimeiraEscondida + l.Escondidas);
        if (dobra is not null) AbrirDobra(dobra);
        var linha = lado.Linhas.Itens.TakeWhile(l => l.Numero != numero).Count();
        if (linha >= lado.Linhas.Itens.Count || Rolagem.Mapa is not { } mapa) return;
        var documento = lado.Editor.Document.GetLineByNumber(linha + 1);
        lado.Editor.Select(documento.Offset + coluna, tamanho);
        if (Quebrado.IsVisible && linha < Quebrado.Items.Count)
        {
            Quebrado.SelectedIndex = linha;
            Quebrado.ScrollIntoView(Quebrado.SelectedItem);
        }
        if (EditorUnificado.IsVisible)
        {
            var i = _unificadas.FindIndex(l => lado == Direito ? l.Direita == numero : l.Esquerda == numero);
            if (i >= 0)
            {
                EditorUnificado.Select(EditorUnificado.Document.GetLineByNumber(i + 1).Offset + 2 + coluna, tamanho);
                EditorUnificado.ScrollToLine(i + 1);
            }
        }
        var x = PainelTexto.ColunaVisual(lado.Fonte[numero - 1].AsSpan(0, coluna)) * lado.Vista.WideSpaceWidth;
        Rolagem.IrPara(Math.Max(0, x - lado.Vista.ActualWidth / 3), mapa.UDaLinha(lado == Direito ? 1 : 0, linha * lado.AlturaLinha));
    }
}
