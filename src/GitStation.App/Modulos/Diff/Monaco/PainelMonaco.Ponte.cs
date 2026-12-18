using System.Text.Json;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Mensagens do JS para o painel de diff.</summary>
public partial class PainelMonaco
{
    PonteMonaco? _ponte;
    ServicoDoTemaDoEditor? _temaDoEditor;

    /// <summary>Antes de abrir o editor (a ponte nasce no primeiro uso).</summary>
    internal void LigarTemaDoEditor(ServicoDoTemaDoEditor? tema) => _temaDoEditor = tema;

    PonteMonaco Ponte => _ponte ??= CriarPonte();

    PonteMonaco CriarPonte()
    {
        var ponte = new PonteMonaco(Area, Estado, this) { TemaDoEditor = _temaDoEditor };
        ponte.Pronto += EnviarOpcoes;
        ponte.Recebeu += AoReceber;
        ponte.Caiu += _pedidosDeTexto.Falhar;
        return ponte;
    }

    /// <summary>Abre o WebView (uma vez). Falso quando não há runtime ou arquivos: a janela usa o diff clássico.</summary>
    internal Task<bool> IniciarAsync() => Ponte.IniciarAsync();

    internal Task<string> AvaliarAsync(string script) => Ponte.AvaliarAsync(script);

    void Fechar() => _ponte?.Fechar();

    void Enviar(string tipo, object? dados = null) => Ponte.Enviar(tipo, dados);

    void AoReceber(string tipo, JsonElement m)
    {
        switch (tipo)
        {
            case "carregado": AoCarregar(m); break;
            case "calcularDiffSvn": CalcularDiffSvnAsync(m).SemEsperar(); break;
            case "mudancaAtual": AoMudancaAtual(m.GetProperty("indice").GetInt32(), m.GetProperty("total").GetInt32()); break;
            case "ocorrenciaBusca" when m.GetProperty("carga").GetInt32() == _carga:
                AtualizarOcorrencias(m.GetProperty("indice").GetInt32(), m.GetProperty("total").GetInt32(), m.GetProperty("limitada").GetBoolean());
                break;
            case "selecao": AoSelecionar(m); break;
            case "historicoDeLinhas": AoPedirHistorico(m); break;
            case "alterado": AoAlterar(m.GetProperty("sujo").GetBoolean()); break;
            case "texto": AoReceberTexto(m.GetProperty("pedido").GetInt32(), m.GetProperty("texto").GetString() ?? ""); break;
            case "tecla": AoTecla(m.GetProperty("tecla").GetString() ?? ""); break;
        }
    }

    async Task CalcularDiffSvnAsync(JsonElement mensagem)
    {
        var pedido = mensagem.GetProperty("pedido").GetInt32();
        var carga = mensagem.GetProperty("carga").GetInt32();
        if (carga != _carga) return;
        var antes = mensagem.GetProperty("antes").Deserialize<string[]>() ?? [];
        var depois = mensagem.GetProperty("depois").Deserialize<string[]>() ?? [];
        var ignorar = mensagem.GetProperty("ignorarEspacos").GetBoolean();
        var blocos = await Task.Run(() => ConstrutorDiff.CompararLinhas(antes, depois, ignorar));
        if (carga == _carga) _ponte?.Enviar("diffSvn", new { Pedido = pedido, Blocos = blocos });
    }

    void AoTecla(string tecla)
    {
        if (tecla == "Salvar") SalvarAsync().SemEsperar();
        else PediuTecla?.Invoke(tecla);
    }
}
