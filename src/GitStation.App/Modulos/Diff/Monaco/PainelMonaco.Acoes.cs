using System.Text.Json;
using System.Windows;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Mudanças por linha que o Monaco calculou, seleção e o que se faz com elas: aplicar trecho, gravar, copiar patch.</summary>
public partial class PainelMonaco
{
    IReadOnlyList<MudancaMonaco> _mudancas = [];
    int _atual = -1;
    (bool Direita, int Inicio, int Fim)? _selecao;
    int _linhaDireita = 1;
    int _pedidoDeTexto;
    TaskCompletionSource<string>? _texto;

    void AoCarregar(JsonElement m)
    {
        if (m.GetProperty("carga").GetInt32() != _carga) return;
        _mudancas = [.. m.GetProperty("mudancas").EnumerateArray().Select(c => new MudancaMonaco(
            c.GetProperty("eIni").GetInt32(), c.GetProperty("eFim").GetInt32(), c.GetProperty("dIni").GetInt32(), c.GetProperty("dFim").GetInt32()))];
        if (_mudancas.Count == 0) DefinirFicha("Sem mudanças");
        else if (_atual < 0) DefinirFicha(_mudancas.Count == 1 ? "1 mudança" : $"{_mudancas.Count} mudanças");
    }

    void AoMudancaAtual(int indice, int total)
    {
        _atual = indice;
        DefinirFicha($"Mudança {indice + 1} de {total}");
    }

    void AoSelecionar(JsonElement m)
    {
        var direita = m.GetProperty("lado").GetString() == "dir";
        if (direita) _linhaDireita = m.GetProperty("linha").GetInt32();
        var intervalo = m.GetProperty("intervalo");
        if (intervalo.ValueKind == JsonValueKind.Array) _selecao = (direita, intervalo[0].GetInt32(), intervalo[1].GetInt32());
        else if (_selecao is { } s && s.Direita == direita) _selecao = null;
    }

    void AoAlterar(bool sujo)
    {
        Sujo = sujo;
        Salvar.Visibility = sujo ? Visibility.Visible : Visibility.Collapsed;
    }

    void AoReceberTexto(int pedido, string texto)
    {
        if (pedido == _pedidoDeTexto) _texto?.TrySetResult(texto);
    }

    /// <summary>Texto do lado direito como está no editor, com o fim de linha do arquivo.</summary>
    internal Task<string> PedirTextoAsync()
    {
        _texto = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enviar("pedirTexto", new { Pedido = ++_pedidoDeTexto });
        return _texto.Task;
    }

    void AoSalvar(object sender, RoutedEventArgs e) => _ = SalvarAsync();

    /// <summary>Grava o lado direito na área de trabalho, na codificação e no BOM originais. Falso se não gravou.</summary>
    internal async Task<bool> SalvarAsync()
    {
        if (!Sujo || _arquivo is not { } arquivo || _modelo?.Direita is not { } original || !PodeEditar(_modelo)) return false;
        Salvar.IsEnabled = false;
        try
        {
            var texto = await PedirTextoAsync();
            var resultado = await EdicaoDaPasta.SalvarAsync(_repo, arquivo.Caminho, original, texto);
            if (!resultado.EhOk)
            {
                await new DialogosDiff(Window.GetWindow(this)).MostrarErroAsync(resultado.Erro);
                return false;
            }
            Enviar("salvo");
            AoAlterar(false);
            AlterouArquivo?.Invoke();
            return true;
        }
        finally { Salvar.IsEnabled = true; }
    }

    async void AoCopiarPatch(object sender, RoutedEventArgs e)
    {
        if (_arquivo is not { } arquivo || _modelo is not { } modelo || _servico is null) return;
        var carga = _carga;
        var patch = await _servico.ObterPatchAsync(_repo, arquivo, modelo, _escopo, _revisoes);
        if (carga != _carga) return;
        var dialogos = new DialogosDiff(Window.GetWindow(this));
        if (!patch.EhOk)
        {
            await dialogos.MostrarErroAsync(patch.Erro);
            return;
        }
        try { Clipboard.SetText(patch.Valor); }
        catch (System.Runtime.InteropServices.ExternalException ex) { await dialogos.InformarAsync("Falha ao copiar patch", ex.Message); }
    }

    void AoAbrirExterno(object sender, RoutedEventArgs e)
    {
        if (_arquivo is not { } arquivo) return;
        var usado = EditorExterno.Abrir(Window.GetWindow(this), System.IO.Path.Combine(_repo, arquivo.Caminho), _linhaDireita, _preferencias?.Valor.EditorExternoDiff);
        if (usado is not null && usado != _preferencias?.Valor.EditorExternoDiff) _preferencias?.Alterar(p => p with { EditorExternoDiff = usado });
    }

    void ConfigurarTrechos(ArquivoAlterado arquivo)
    {
        var local = PermiteEditar && _revisoes is null && arquivo.Tipo == TipoAlteracao.Modificado && _escopo != EscopoDoDiff.Todas;
        AcoesTrecho.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        var retirar = _escopo == EscopoDoDiff.Staging;
        AcaoIndice.Texto = retirar ? "Retirar da staging" : "Adicionar à staging";
        AcaoIndice.Icone = retirar ? Wpf.Ui.Controls.SymbolRegular.Subtract24 : Wpf.Ui.Controls.SymbolRegular.Add24;
        AcaoIndice.ToolTip = retirar ? "Retira a seleção ou a mudança atual da staging" : "Adiciona a seleção ou a mudança atual à staging";
        DescartarTrecho.Visibility = _escopo == EscopoDoDiff.AreaDeTrabalho ? Visibility.Visible : Visibility.Collapsed;
    }

    async void AoAplicarTrecho(object sender, RoutedEventArgs e)
    {
        if (_arquivo is not { } arquivo || _modelo is not { } modelo || _servico is null) return;
        if (Sujo)
        {
            await new DialogosDiff(Window.GetWindow(this)).InformarAsync("Salve antes", "Grave a edição do lado direito antes de mexer na staging.");
            return;
        }
        var acao = sender == DescartarTrecho ? AcaoTrecho.Descartar : _escopo == EscopoDoDiff.Staging ? AcaoTrecho.Retirar : AcaoTrecho.Adicionar;
        var (esquerda, direita) = MudancaMonaco.Linhas(_mudancas, _selecao, _atual, _linhaDireita);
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
