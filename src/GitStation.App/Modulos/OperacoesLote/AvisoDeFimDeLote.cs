using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.CherryPick;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.Core.Saida;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.OperacoesLote;

internal sealed record AvisoDeFimDeLote(string Titulo, string Texto, ControlAppearance Aparencia)
{
    internal static AvisoDeFimDeLote De(IResumoDoLote resumo)
    {
        var texto = resumo switch
        {
            ResumoDoLote<ResultadoDeCherryPick> cherry => JanelaCherryPickViewModel.DescreverResultadoDireto(Resultado.Ok(cherry)),
            ResumoDoLote<ResultadoDeStashDeCommits> stash => JanelaCherryPickViewModel.DescreverResultadoDoStash(Resultado.Ok(stash)),
            ResumoDoLote<ResultadoDaFila> fila => DescreverFila(fila),
            _ => FormatadorDeResumo.Totais(resumo),
        };
        var aparencia = resumo.Erros > 0 ? ControlAppearance.Danger
            : resumo.Avisos > 0 || resumo.Interrompido ? ControlAppearance.Caution : ControlAppearance.Success;
        return new(resumo.Operacao, texto, aparencia);
    }

    static string DescreverFila(ResumoDoLote<ResultadoDaFila> fila)
    {
        var aplicados = fila.Itens.Sum(i => i.Resultado.Dados?.Aplicados ?? 0);
        var pulados = fila.Itens.Sum(i => i.Resultado.Dados?.Pulados ?? 0);
        var texto = Plural.De(aplicados, "commit aplicado", "commits aplicados");
        if (pulados > 0) texto += $" · {Plural.De(pulados, "pulado")}";
        if (fila.Itens.Any(i => i.Resultado.Dados?.Pausou == true)) return $"Fila pausada · {texto}.";
        if (fila.Interrompido || fila.Avisos > 0 || fila.Erros > 0)
            return $"{texto} · {FormatadorDeResumo.Totais(fila)}. Veja os detalhes na Saída.";
        return $"Fila concluída · {texto}.";
    }
}
