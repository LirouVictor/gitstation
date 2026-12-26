using GitStation.App.Localizacao;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Leitura dos commits: carga, próxima página, cancelamento e falha.</summary>
public sealed partial class PainelDeHistorico
{
    public Task CarregarAsync(string escopo, bool merges, bool atualizarBranches = false, FiltroHistorico? filtro = null)
    {
        if (_descartado) return Task.CompletedTask;
        if (filtro is not null) _filtro = filtro;
        _consulta = (escopo, merges);
        _continuacao = null;
        _temMais = false;
        return CarregarTrechoAsync(escopo, merges, paginar: SomenteConsulta && _filtro == new FiltroHistorico(),
            atualizarBranches, expandir: false);
    }

    internal bool PodeCarregarMais => _temMais && !_carregando && !_descartado;

    internal Task CarregarMaisAsync() => PodeCarregarMais
        ? CarregarTrechoAsync(_consulta.Escopo, _consulta.Merges, paginar: true, atualizarBranches: false, expandir: true)
        : Task.CompletedTask;

    internal void CancelarLeitura(bool atualizarBranches)
    {
        if (_consultaEmCurso is not { } leitura) return;
        if (atualizarBranches && _leituraDoMapa is not null) InvalidarMapa();
        if (leitura.IsCancellationRequested) return;
        _leitura++;
        CancelarFiltro();
        leitura.Cancel();
    }

    async Task CarregarTrechoAsync(string escopo, bool merges, bool paginar, bool atualizarBranches, bool expandir)
    {
        if (_descartado) return;
        var leitura = ++_leitura;
        CancelarFiltro();
        _consultaEmCurso?.Cancel();
        using var cancelar = _consultaEmCurso = new();
        _carregando = true;
        if (atualizarBranches) InvalidarMapa();
        if (!SomenteConsulta) _leituraDoMapa ??= MontarMapaEmSegundoPlanoAsync();
        var mapa = _leituraDoMapa;
        Status = Textos.Ler(expandir ? "CarregandoMaisHistorico" : "Carregando");
        DescricaoDoVazio = Textos.Ler("AjusteOsFiltros");
        try
        {
            if (paginar)
            {
                await CarregarPaginaAsync(leitura, escopo, merges, expandir, cancelar.Token);
                return;
            }
            var lido = await Task.Run(() => leitor.LerAsync(Projeto.Caminho, escopo, merges, cancelar.Token), cancelar.Token);
            if (leitura != _leitura) return;
            if (!lido.EhOk)
            {
                await MostrarFalhaAsync(leitura, escopo, preservarParcial: false, lido.Erro.Causa, cancelar.Token);
                return;
            }
            _situacaoParcial = null;
            if (!await AplicarLeituraAsync(leitura, lido.Valor, parcial: false)) return;
            if (mapa is not null) await AplicarMapaAsync(mapa, leitura);
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested) { }
        finally
        {
            try
            {
                // Mesmo com falha ou substituição no log, o mapa ainda ocupa a vaga do painel.
                if (mapa is not null) await mapa;
            }
            finally
            {
                if (ReferenceEquals(_consultaEmCurso, cancelar))
                {
                    _consultaEmCurso = null;
                    _carregando = false;
                }
            }
        }
    }

    async Task MostrarFalhaAsync(int leitura, string escopo, bool preservarParcial, string erro, CancellationToken cancelar)
    {
        if (preservarParcial && _commits.Count > 0)
        {
            _situacaoParcial = Textos.Formatar("HistoricoParcial", erro);
            if (_historico is { } historico)
            {
                _historico = historico with { Leitura = leitura };
                await SolicitarFiltroAsync();
            }
            return;
        }
        var semReferencia = !string.IsNullOrWhiteSpace(escopo) && !await leitor.ReferenciaExisteAsync(Projeto.Caminho, escopo, cancelar);
        if (leitura != _leitura) return;
        (_commits, _historico, _temMais) = ([], null, false);
        _continuacao = null;
        Status = semReferencia ? Textos.Ler("HistoricoSemReferenciaStatus") : erro;
        if (semReferencia) DescricaoDoVazio = Textos.Formatar("HistoricoSemReferencia", escopo.Trim());
        Visao = null;
    }

    async Task<bool> AplicarLeituraAsync(int leitura, IReadOnlyList<CommitLinha> lidos, bool parcial)
    {
        var commits = lidos.ToList();
        var (indice, grafo) = await Task.Run(() => (new IndiceCommits(commits), GrafoDeCommits.Montar(commits)));
        if (leitura != _leitura) return false;
        _historico = new(leitura, commits, indice, grafo, parcial);
        await SolicitarFiltroAsync();
        return leitura == _leitura;
    }
}
