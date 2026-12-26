using System.Text;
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
        ponte.PediuBlocos += json => CalcularDiffSvnAsync(json).SemEsperar();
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

    /// <summary>
    /// Interpreta e compara fora da thread da UI. Pedido de carga já trocada (no recebimento ou ao terminar) não tem
    /// resposta: o diff-svn.js cancela ou esgota o prazo e fica com o diff do próprio Monaco. Pedido malformado da carga
    /// atual tem resposta sem blocos, para o JS usar o diff do Monaco já.
    /// </summary>
    async Task CalcularDiffSvnAsync(string json)
    {
        var atual = _carga;
        var resposta = await Task.Run(() => ResponderPedidoDeBlocos(json, atual));
        if (resposta is not null && atual == _carga) _ponte?.Enviar("diffSvn", resposta);
    }

    internal static object? ResponderPedidoDeBlocos(string json, int carga)
    {
        if (LerPedidoDeBlocos(json, carga) is { } p) return new { p.Pedido, Blocos = ConstrutorDiff.CompararLinhas(p.Antes, p.Depois, p.IgnorarEspacos) };
        return IdentificarPedidoMalformado(json, carga) is { } pedido ? new { Pedido = pedido, Blocos = (object?)null } : null;
    }

    /// <summary>
    /// O "pedido" de uma mensagem que <see cref="LerPedidoDeBlocos"/> recusou, lido mesmo com o JSON cortado ou com os
    /// lados fora do formato. Só quando "pedido" e "carga" aparecem uma vez cada, no nível de cima, como inteiros, e a carga
    /// é a atual. Sem isso não há a quem responder com segurança: o JS esgota o prazo, como antes.
    /// </summary>
    static int? IdentificarPedidoMalformado(string json, int carga)
    {
        int? pedido = null, cargaLida = null;
        var repetido = false;
        var leitor = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), isFinalBlock: false, state: default);
        try
        {
            if (!leitor.Read() || leitor.TokenType != JsonTokenType.StartObject) return null;
            while (leitor.Read() && leitor.TokenType == JsonTokenType.PropertyName)
            {
                var nome = leitor.GetString();
                if (!leitor.Read()) break;
                if (nome is "pedido" or "carga")
                {
                    int? valor = leitor.TokenType == JsonTokenType.Number && leitor.TryGetInt32(out var v) ? v : null;
                    if (valor is null) return null;
                    ref var destino = ref nome == "pedido" ? ref pedido : ref cargaLida;
                    repetido |= destino is not null;
                    destino = valor;
                }
                else if (!leitor.TrySkip()) break;
            }
        }
        catch (JsonException) { }
        return !repetido && cargaLida == carga ? pedido : null;
    }

    /// <summary>
    /// O "calcularDiffSvn" do diff-svn.js; nulo se a mensagem não tiver o formato esperado ou for de outra carga (aí os
    /// dois lados nem viram string[]).
    /// </summary>
    internal static PedidoDeBlocos? LerPedidoDeBlocos(string json, int carga)
    {
        try
        {
            using var documento = JsonDocument.Parse(json);
            var m = documento.RootElement;
            var pedido = m.GetProperty("pedido").GetInt32();
            if (m.GetProperty("carga").GetInt32() != carga) return null;
            return new(pedido, carga, m.GetProperty("antes").Deserialize<string[]>() ?? [], m.GetProperty("depois").Deserialize<string[]>() ?? [],
                m.GetProperty("ignorarEspacos").GetBoolean());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    internal sealed record PedidoDeBlocos(int Pedido, int Carga, string[] Antes, string[] Depois, bool IgnorarEspacos);

    void AoTecla(string tecla)
    {
        if (tecla == "Salvar") SalvarAsync().SemEsperar();
        else PediuTecla?.Invoke(tecla);
    }
}
