using GitStation.App.Localizacao;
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
    readonly PedidosDeTexto _pedidosDeTexto = new();
    bool _salvando;

    void AoCarregar(JsonElement m)
    {
        if (m.GetProperty("carga").GetInt32() != _carga) return;
        _mudancas = [.. m.GetProperty("mudancas").EnumerateArray().Select(c => new MudancaMonaco(
            c.GetProperty("eIni").GetInt32(), c.GetProperty("eFim").GetInt32(), c.GetProperty("dIni").GetInt32(), c.GetProperty("dFim").GetInt32()))];
        if (_mudancas.Count == 0) DefinirFicha(Textos.Ler("DiffSemMudancas"));
        else if (_atual < 0) DefinirFicha(Core.Plural.De(_mudancas.Count, "Mudancas"));
    }

    void AoMudancaAtual(int indice, int total)
    {
        _atual = indice;
        DefinirFicha(Textos.Formatar("MonacoMudancaDe", indice + 1, total));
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
        _pedidosDeTexto.Responder(pedido, texto);
    }

    /// <summary>Texto do lado direito como está no editor, com o fim de linha do arquivo.</summary>
    internal Task<string> PedirTextoAsync()
    {
        if (Ponte.Parou) return Task.FromException<string>(new EditorParouException());
        var (numero, texto) = _pedidosDeTexto.Novo();
        Enviar("pedirTexto", new { Pedido = numero });
        return texto;
    }

    void AoSalvar(object sender, RoutedEventArgs e) => SalvarAsync().SemEsperar();

    /// <summary>Grava o lado direito na área de trabalho, na codificação e no BOM originais. Falso se não gravou.</summary>
    internal async Task<bool> SalvarAsync()
    {
        if (!Sujo || _arquivo is not { } arquivo || _modelo?.Direita is not { } original || !PodeEditar(_modelo)) return false;
        // Ctrl+S e o botão juntos: um salvamento por vez (o botão desabilitado não segura o atalho).
        if (_salvando) return false;
        _salvando = true;
        Salvar.IsEnabled = false;
        try
        {
            string texto;
            try { texto = await PedirTextoAsync(); }
            catch (EditorParouException parou)
            {
                await new DialogosDiff(Window.GetWindow(this)).MostrarErroAsync(ErroDoEditorParado(parou));
                return false;
            }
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
        finally { Salvar.IsEnabled = true; _salvando = false; }
    }

    internal static Core.Erro ErroDoEditorParado(EditorParouException parou) =>
        new(Textos.Ler(parou.SemResposta ? "EditorSemRespostaSemGravar" : "EditorParouSemGravar"), Textos.Ler("EditorParouSemGravarDetalhe"));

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
        catch (System.Runtime.InteropServices.ExternalException ex) { await dialogos.InformarAsync(Textos.Ler("MonacoFalhaPatch"), ex.Message); }
    }

    void ConfigurarTrechos(ArquivoAlterado arquivo)
    {
        var local = PermiteEditar && _revisoes is null && arquivo.Tipo == TipoAlteracao.Modificado && _escopo != EscopoDoDiff.Todas;
        AcoesTrecho.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        var retirar = _escopo == EscopoDoDiff.Staging;
        AcaoIndice.Texto = Textos.Ler(retirar ? "MonacoRetirarStaging" : "MonacoAdicionarStaging");
        AcaoIndice.Icone = retirar ? Wpf.Ui.Controls.SymbolRegular.Subtract24 : Wpf.Ui.Controls.SymbolRegular.Add24;
        AcaoIndice.ToolTip = Textos.Ler(retirar ? "MonacoRetiraDica" : "MonacoAdicionaDica");
        DescartarTrecho.Visibility = _escopo == EscopoDoDiff.AreaDeTrabalho ? Visibility.Visible : Visibility.Collapsed;
    }

    async void AoAplicarTrecho(object sender, RoutedEventArgs e)
    {
        if (_arquivo is not { } arquivo || _modelo is not { } modelo || _servico is null) return;
        if (Sujo)
        {
            await new DialogosDiff(Window.GetWindow(this)).InformarAsync(Textos.Ler("MonacoSalveAntes"), Textos.Ler("MonacoGraveAntes"));
            return;
        }
        var acao = sender == DescartarTrecho ? AcaoTrecho.Descartar : _escopo == EscopoDoDiff.Staging ? AcaoTrecho.Retirar : AcaoTrecho.Adicionar;
        var (esquerda, direita) = MudancaMonaco.Linhas(_mudancas, _selecao, _atual, _linhaDireita);
        if (esquerda.Count + direita.Count == 0) return;
        var dialogos = new DialogosDiff(Window.GetWindow(this));
        AcoesTrecho.IsEnabled = false;
        try
        {
            if (acao == AcaoTrecho.Descartar && !await dialogos.ConfirmarAsync(new(Textos.Ler("MonacoDescartarTrecho"),
                    Textos.Formatar("MonacoPerderSelecionadas", arquivo.Caminho), []) { Destrutiva = true })) return;
            var resultado = await _servico.AplicarTrechoAsync(_repo, arquivo, modelo, acao, esquerda, direita);
            if (!resultado.EhOk) await dialogos.MostrarErroAsync(resultado.Erro);
            else AlterouArquivo?.Invoke();
        }
        finally { AcoesTrecho.IsEnabled = true; }
    }
}
