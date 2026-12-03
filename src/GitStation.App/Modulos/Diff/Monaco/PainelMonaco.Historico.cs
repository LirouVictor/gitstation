using System.Text.Json;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

public partial class PainelMonaco
{
    internal event Action<string, string, IntervaloDeLinhas>? PediuHistoricoDeLinhas;

    void AoPedirHistorico(JsonElement dados)
    {
        if (dados.GetProperty("carga").GetInt32() != _carga || _arquivo is not { } arquivo || _modelo is not { } modelo) return;
        var direita = dados.GetProperty("lado").GetString() == "dir";
        var revisao = direita ? modelo.RevisaoDireita : modelo.RevisaoEsquerda;
        var intervalo = LerIntervalo(dados);
        var numeroDeLinhas = direita ? modelo.Dir.Count : modelo.Esq.Count;
        var caminho = direita ? arquivo.Caminho : arquivo.Antigo ?? arquivo.Caminho;
        if (revisao is not null && intervalo.Valido && intervalo.Fim <= numeroDeLinhas)
            PediuHistoricoDeLinhas?.Invoke(revisao, caminho, intervalo);
    }

    internal static IntervaloDeLinhas LerIntervalo(JsonElement dados)
    {
        var intervalo = dados.GetProperty("intervalo");
        return new(intervalo[0].GetInt32(), intervalo[1].GetInt32());
    }
}
