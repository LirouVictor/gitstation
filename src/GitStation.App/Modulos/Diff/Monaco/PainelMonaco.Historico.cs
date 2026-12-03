using System.Text.Json;
using System.Windows;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.Diff.Monaco;

public partial class PainelMonaco
{
    internal event Action<string, string, IntervaloDeLinhas>? PediuHistoricoDeLinhas;

    async void AoPedirHistorico(JsonElement dados)
    {
        if (dados.GetProperty("carga").GetInt32() != _carga || _arquivo is not { } arquivo || _modelo is not { } modelo) return;
        var direita = dados.GetProperty("lado").GetString() == "dir";
        var revisao = direita ? modelo.RevisaoDireita : modelo.RevisaoEsquerda;
        var intervalo = LerIntervalo(dados);
        var numeroDeLinhas = direita ? modelo.Dir.Count : modelo.Esq.Count;
        var caminho = direita ? arquivo.Caminho : arquivo.Antigo ?? arquivo.Caminho;
        if (revisao is null || !intervalo.Valido || intervalo.Fim > numeroDeLinhas) return;
        if (_revisoes is null && !direita && _servico is { } servico && modelo.Esquerda is { } esquerda)
        {
            var carga = _carga;
            var corresponde = await servico.LinhasLocaisCorrespondemAoCommitAsync(_repo, revisao, caminho, esquerda);
            if (carga != _carga || !IsLoaded) return;
            if (!corresponde)
            {
                await new DialogosDiff(Window.GetWindow(this)).InformarAsync("Histórico das linhas",
                    "As linhas da prévia diferem do conteúdo gravado no commit. Abra o arquivo nessa revisão no Explorador para consultar o histórico.");
                return;
            }
        }
        PediuHistoricoDeLinhas?.Invoke(revisao, caminho, intervalo);
    }

    internal static IntervaloDeLinhas LerIntervalo(JsonElement dados)
    {
        var intervalo = dados.GetProperty("intervalo");
        return new(intervalo[0].GetInt32(), intervalo[1].GetInt32());
    }
}
