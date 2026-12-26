using System.Windows.Data;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Mapa das branches de cada commit, lido em segundo plano, e a consulta "em quais branches está".</summary>
public sealed partial class PainelDeHistorico
{
    async Task<MapaBranches?> AplicarMapaAsync(Task<MapaBranches?> mapa, int leitura)
    {
        var resultado = await mapa;
        if (leitura == _leitura && ReferenceEquals(mapa, _leituraDoMapa))
        {
            _mapa = resultado;
            if (Visao is ListCollectionView vista)
                foreach (LinhaDeCommit linha in vista.SourceCollection) linha.Mapa = resultado;
        }
        return resultado;
    }

    async Task<MapaBranches?> MontarMapaEmSegundoPlanoAsync()
    {
        var cancelar = _cancelarMapa = new();
        try
        {
            var resultado = await Task.Run(() => leitor.MontarMapaAsync(Projeto.Caminho, cancelar.Token), cancelar.Token);
            return resultado.EhOk ? resultado.Valor : null;
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_cancelarMapa, cancelar))
            {
                _cancelarMapa = null;
                cancelar.Dispose();
            }
        }
    }

    void InvalidarMapa()
    {
        var (cancelar, leitura) = (_cancelarMapa, _leituraDoMapa);
        (_leituraDoMapa, _mapa, _cancelarMapa) = (null, null, null);
        if (cancelar is not null && leitura is not null) CancelarMapaAsync(cancelar, leitura).SemEsperar();
        LimparBranches();
    }

    static async Task CancelarMapaAsync(CancellationTokenSource cancelar, Task<MapaBranches?> leitura)
    {
        // O runner encerra e espera o Git no callback de cancelamento.
        using (cancelar)
            await Task.WhenAll(cancelar.CancelAsync(), leitura).ConfigureAwait(false);
    }

    public async Task VerBranchesAsync()
    {
        if (_descartado || Selecionada is not { } linha) return;
        MostraBranches = !MostraBranches;
        if (!MostraBranches) return;
        Branches = [];
        EstadoDasBranches = Textos.Ler("HistoricoProcurandoBranches");
        var leituraDoMapa = _leituraDoMapa;
        var mapa = _mapa;
        if (mapa is null)
        {
            leituraDoMapa = _leituraDoMapa ??= MontarMapaEmSegundoPlanoAsync();
            mapa = await AplicarMapaAsync(leituraDoMapa, _leitura);
            if (!ReferenceEquals(leituraDoMapa, _leituraDoMapa) || Selecionada != linha || !MostraBranches) return;
        }
        var resultado = mapa is not null ? GitStation.Core.Resultado.Ok(mapa.De(linha.Commit.Hash))
            : await leitor.ConsultarBranchesDoCommitAsync(Projeto.Caminho, linha.Commit.Hash);
        if (!ReferenceEquals(leituraDoMapa, _leituraDoMapa) || Selecionada != linha || !MostraBranches) return;
        Branches = resultado.ValorOu([]);
        EstadoDasBranches = !resultado.EhOk ? resultado.Erro.ToString()
            : Branches.Count == 0 ? Textos.Ler("HistNenhumaBranch") : Textos.Formatar("HistBranchesQueContem", Branches.Count);
    }

    void LimparBranches()
    {
        MostraBranches = false;
        Branches = [];
        EstadoDasBranches = "";
    }
}
