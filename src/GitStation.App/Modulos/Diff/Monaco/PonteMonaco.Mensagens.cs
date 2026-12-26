using System.Globalization;
using System.Text.Json;
using GitStation.App.Localizacao;
using Microsoft.Web.WebView2.Core;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Mensagens JSON entre o C# e a página: fila até o "pronto", envio e recebimento.</summary>
internal sealed partial class PonteMonaco
{
    internal void Enviar(string tipo, object? dados = null)
    {
        if (Parou) return;
        var json = SerializarMensagem(tipo, dados);
        if (_pronto)
        {
            Tocar(core => core.PostWebMessageAsJson(json));
            return;
        }
        if (SoOUltimo.Contains(tipo)) _fila.RemoveAll(m => SoOUltimo.Contains(m.Tipo));
        _fila.Add((tipo, json));
    }

    internal static string SerializarMensagem(string tipo, object? dados) => JsonSerializer.Serialize(new { tipo, dados }, Json);

    /// <summary>Todas as chaves "Monaco*" dos recursos, no idioma da tela: texto novo na página só precisa da chave no .resx.</summary>
    internal static string PrepararLocalizacao()
    {
        var dados = new
        {
            Idioma = CultureInfo.CurrentUICulture.Name,
            Textos = Textos.ChavesComPrefixo("Monaco").ToDictionary(chave => chave, Textos.Ler, StringComparer.Ordinal),
        };
        return "globalThis.gitstationLocalizacao = " + JsonSerializer.Serialize(dados, Json) + ";";
    }

    void AoReceber(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != AmbienteMonaco.Endereco) return;
        var json = e.WebMessageAsJson;
        if (PediuBlocos is { } pediuBlocos && EhPedidoDeBlocos(json))
        {
            pediuBlocos(json);
            return;
        }
        using var documento = JsonDocument.Parse(json);
        var tipo = documento.RootElement.GetProperty("tipo").GetString() ?? "";
        if (tipo == "pronto") AoPronto();
        else Recebeu?.Invoke(tipo, documento.RootElement);
    }

    // O diff-svn.js monta o objeto com "tipo" primeiro e o WebView2 preserva a ordem. Outro formato cai no caminho comum.
    internal static bool EhPedidoDeBlocos(string json) => json.StartsWith("{\"tipo\":\"calcularDiffSvn\"", StringComparison.Ordinal);

    void AoPronto()
    {
        _pronto = true;
        estado.Text = "";
        DefinirVisibilidade(_visivel);
        EnviarTema();
        Pronto?.Invoke();
        var fila = _fila.ToList();
        _fila.Clear();
        foreach (var (_, json) in fila)
            if (!Tocar(core => core.PostWebMessageAsJson(json))) break;
    }
}
