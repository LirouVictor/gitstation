using System.Windows.Data;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public sealed partial class PainelDeHistorico
{
    static readonly SemaphoreSlim VagasDeFiltro = new(Math.Clamp(Environment.ProcessorCount - 1, 1, 4));

    sealed record HistoricoLido(int Leitura, List<CommitLinha> Commits, IndiceCommits Indice,
        IReadOnlyList<LinhaDoGrafo> Grafo, bool Parcial, PublicacaoDePagina? Pagina = null);

    HistoricoLido? _historico;
    Task _aplicacaoEmCurso = Task.CompletedTask;
    bool _filtroPendente;
    CancellationTokenSource? _calculoEmCurso;

    public void Filtrar(FiltroHistorico filtro) => FiltrarAsync(filtro).SemEsperar();

    internal Task FiltrarAsync(FiltroHistorico filtro)
    {
        if (_descartado) return Task.CompletedTask;
        if (filtro == _filtro) return _aplicacaoEmCurso.IsCompleted ? Task.CompletedTask : _aplicacaoEmCurso;
        _filtro = filtro;
        return SolicitarFiltroAsync();
    }

    Task SolicitarFiltroAsync()
    {
        if (_historico?.Leitura != _leitura) return Task.CompletedTask;
        _calculoEmCurso?.Cancel();
        _filtroPendente = true;
        if (_aplicacaoEmCurso.IsCompleted) _aplicacaoEmCurso = AplicarFiltrosPendentesAsync();
        return _aplicacaoEmCurso;
    }

    void CancelarFiltro()
    {
        _filtroPendente = false;
        _calculoEmCurso?.Cancel();
    }

    async Task AplicarFiltrosPendentesAsync()
    {
        // A fila pertence ao Dispatcher. Pedidos do mesmo turno convergem para o último filtro.
        await Task.Yield();
        while (_filtroPendente && _historico is { } historico)
        {
            _filtroPendente = false;
            using var cancelar = new CancellationTokenSource();
            _calculoEmCurso = cancelar;
            var filtro = _filtro;
            try
            {
                var (indices, grafo) = await Task.Run(() => CalcularFiltroAsync(historico, filtro, cancelar.Token));
                if (!cancelar.IsCancellationRequested && await ConfirmarPaginaAsync(historico, cancelar.Token))
                    PublicarFiltro(historico, indices, grafo, cancelar.Token);
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested) { }
            finally
            {
                _calculoEmCurso = null;
            }
        }
    }

    static async Task<(int[] Indices, IReadOnlyList<LinhaDoGrafo> Grafo)> CalcularFiltroAsync(
        HistoricoLido historico, FiltroHistorico filtro, CancellationToken cancelar)
    {
        await VagasDeFiltro.WaitAsync(cancelar).ConfigureAwait(false);
        try
        {
            var indices = historico.Indice.Buscar(filtro);
            cancelar.ThrowIfCancellationRequested();
            if (indices.Length == historico.Commits.Count) return (indices, historico.Grafo);
            var filtrados = Array.ConvertAll(indices, i => historico.Commits[i]);
            return (indices, GrafoDeCommits.Montar(filtrados, cancelar));
        }
        finally
        {
            VagasDeFiltro.Release();
        }
    }

    void PublicarFiltro(HistoricoLido historico, int[] indices, IReadOnlyList<LinhaDoGrafo> grafo, CancellationToken cancelar)
    {
        if (!ReferenceEquals(_commits, historico.Commits))
        {
            _commits = historico.Commits;
            if (!historico.Parcial) _marcados.IntersectWith(_commits.Select(c => c.Hash));
        }
        var linhas = new List<LinhaDeCommit>(indices.Length);
        for (var i = 0; i < indices.Length; i++)
        {
            var linha = Linha(indices[i]);
            linha.Grafo = grafo[i];
            linhas.Add(linha);
        }

        var hash = Selecionada?.Commit.Hash;
        var visao = new ListCollectionView(linhas);
        if (Visao is ListCollectionView antiga)
            foreach (var ordenacao in antiga.SortDescriptions) visao.SortDescriptions.Add(ordenacao);
        Visao = visao;
        if (cancelar.IsCancellationRequested) return;
        if (hash is not null) Selecionada = linhas.Find(l => l.Commit.Hash == hash);
        if (cancelar.IsCancellationRequested) return;
        var contagem = linhas.Count == _commits.Count ? Textos.Formatar("ContagemCommits", _commits.Count)
            : Textos.Formatar("ContagemCommitsFiltrados", linhas.Count, _commits.Count);
        Status = _situacaoParcial is null ? contagem : Textos.Formatar("HistoricoRecorte", contagem, _situacaoParcial);
    }
}
