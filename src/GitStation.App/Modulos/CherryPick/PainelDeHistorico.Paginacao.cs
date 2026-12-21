using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

public sealed partial class PainelDeHistorico
{
    sealed class PublicacaoDePagina(PaginaDoHistorico pagina, bool expandiu)
    {
        public PaginaDoHistorico Pagina { get; } = pagina;
        public bool Expandiu { get; } = expandiu;
        public Resultado<RevisaoDoHistorico>? RevisaoAtual { get; set; }
    }

    async Task CarregarPaginaAsync(int leitura, string escopo, bool merges, bool expandir, CancellationToken cancelar)
    {
        var anteriores = _commits;
        var continuacao = expandir ? _continuacao : null;
        var historicoAnterior = _historico;
        // As páginas já lidas são imutáveis. A conferência imediatamente anterior à publicação libera seu uso.
        var revisao = continuacao?.TemPaginaNoBuffer(LimiteInicial) == true
            ? Resultado.Ok(continuacao.Revisao)
            : await Task.Run(() => leitor.FotografarAsync(Projeto.Caminho, escopo, merges, cancelar), cancelar);
        var erro = Textos.Ler("HistoricoRevisaoMudou");
        for (var tentativa = 0; tentativa < 2 && leitura == _leitura; tentativa++)
        {
            if (!revisao.EhOk)
            {
                erro = revisao.Erro.Causa;
                break;
            }

            var atual = await Task.Run(() => PrepararPaginaAsync(leitura, revisao.Valor, anteriores, continuacao, expandir, cancelar), cancelar);
            if (leitura != _leitura) return;
            if (!atual.EhOk)
            {
                erro = atual.Erro.Causa;
                break;
            }

            _historico = atual.Valor;
            await SolicitarFiltroAsync();
            if (leitura != _leitura || _historico?.Pagina is null) return;
            revisao = atual.Valor.Pagina!.RevisaoAtual ?? revisao;
            _historico = historicoAnterior;
            continuacao = null;
        }

        if (leitura == _leitura)
            await MostrarFalhaAsync(leitura, escopo, expandir, revisao.EhOk ? erro : revisao.Erro.Causa, cancelar);
    }

    async Task<bool> ConfirmarPaginaAsync(HistoricoLido historico, CancellationToken cancelar)
    {
        if (historico.Pagina is not { } publicacao) return true;
        var pagina = publicacao.Pagina;
        var revisao = pagina.Revisao;
        var atual = await Task.Run(() => leitor.FotografarAsync(revisao.Repositorio, revisao.Escopo, revisao.Merges, cancelar), cancelar);
        if (cancelar.IsCancellationRequested || historico.Leitura != _leitura) return false;
        publicacao.RevisaoAtual = atual;
        if (!atual.EhOk || atual.Valor != revisao) return false;

        if (publicacao.Expandiu && pagina.Reiniciou) InvalidarMapa();
        if (cancelar.IsCancellationRequested || historico.Leitura != _leitura) return false;
        _continuacao = pagina.Continuacao;
        _temMais = _continuacao is not null;
        _situacaoParcial = _temMais ? Textos.Ler("RoleParaMaisHistorico") : null;
        _historico = historico with { Pagina = null };
        return true;
    }

    async Task<Resultado<HistoricoLido>> PrepararPaginaAsync(int leitura, RevisaoDoHistorico revisao,
        IReadOnlyList<CommitLinha> anteriores, ContinuacaoDoHistorico? continuacao, bool expandir, CancellationToken cancelar)
    {
        var lida = await leitor.LerPaginaAsync(revisao, LimiteInicial, anteriores, continuacao, cancelar);
        return lida.Mapear(pagina =>
        {
            List<CommitLinha> commits = pagina.Reiniciou ? [.. pagina.Commits] : [.. anteriores, .. pagina.Commits];
            return new HistoricoLido(leitura, commits, new IndiceCommits(commits), GrafoDeCommits.Montar(commits, cancelar),
                pagina.Continuacao is not null, new(pagina, expandir));
        });
    }
}
