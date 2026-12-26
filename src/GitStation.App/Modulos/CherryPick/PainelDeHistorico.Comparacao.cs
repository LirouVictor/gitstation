using GitStation.App.Localizacao;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Comparar os commits selecionados: os dois estados ou o intervalo inclusivo.</summary>
public sealed partial class PainelDeHistorico
{
    /// <summary>Os dois commits na ordem de comparar: o mais antigo (mais abaixo na grade) é o "antes" e o mais novo, o "depois".</summary>
    public static (LinhaDeCommit Antes, LinhaDeCommit Depois)? ParaComparar(IEnumerable<LinhaDeCommit> selecionadas)
    {
        var linhas = selecionadas.OrderBy(l => l.Indice).ToArray();
        return linhas.Length == 2 ? (linhas[1], linhas[0]) : null;
    }

    public static RevisoesDoDiff? RevisoesParaComparar(IEnumerable<LinhaDeCommit> selecionadas) =>
        ParaComparar(selecionadas) is var (antes, depois) ? new(depois.Commit.Hash, antes.Commit.Hash) : null;

    public async Task AtualizarComparacoesAsync(ServicoDiff servico, IReadOnlyList<LinhaDeCommit> selecionadas)
    {
        _intervaloEmCurso?.Cancel();
        _intervaloEmCurso = null;
        IntervaloValidado = null;
        DicaDoIntervalo = DicaDeSelecao;
        QuantidadeSelecionada = selecionadas.Count;
        if (!SomenteConsulta || RevisoesParaComparar(selecionadas) is not { } revisoes) return;

        DicaDoIntervalo = Textos.Ler("HistoricoVerificandoIntervalo");
        using var cancelar = new CancellationTokenSource();
        _intervaloEmCurso = cancelar;
        try
        {
            var validado = await servico.PrepararIntervaloAsync(Projeto.Caminho, revisoes, cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            IntervaloValidado = validado.EhOk ? validado.Valor : null;
            DicaDoIntervalo = validado.EhOk
                ? Textos.Ler("HistComparaIntervalo")
                : validado.Erro.ToString();
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_intervaloEmCurso, cancelar)) _intervaloEmCurso = null;
        }
    }
}
