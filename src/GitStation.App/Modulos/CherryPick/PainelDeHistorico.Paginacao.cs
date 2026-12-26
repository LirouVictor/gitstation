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
        var revisao = continuacao?.TemPaginaNoBuffer(LimiteInicial) == true ? continuacao.Revisao : null;
        var erro = Textos.Ler("HistoricoRevisaoMudou");
        for (var tentativa = 0; tentativa < 2 && leitura == _leitura; tentativa++)
        {
            var atual = await Task.Run(() => PrepararPaginaAsync(leitura, revisao, escopo, merges, anteriores, continuacao, expandir, cancelar), cancelar);
            if (leitura != _leitura) return;
            if (!atual.EhOk)
            {
                erro = atual.Erro.Causa;
                break;
            }

            _historico = atual.Valor;
            await SolicitarFiltroAsync();
            if (leitura != _leitura || _historico?.Pagina is null) return;
            _historico = historicoAnterior;
            var publicacao = atual.Valor.Pagina!;
            if (publicacao.RevisaoAtual is { EhOk: false } falha)
            {
                erro = falha.Erro.Causa;
                break;
            }
            revisao = publicacao.RevisaoAtual?.Valor ?? publicacao.Pagina.Revisao;
            continuacao = null;
        }

        if (leitura == _leitura)
            await MostrarFalhaAsync(leitura, escopo, expandir, erro, cancelar);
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

    async Task<Resultado<HistoricoLido>> PrepararPaginaAsync(int leitura, RevisaoDoHistorico? revisao, string escopo,
        bool merges, IReadOnlyList<CommitLinha> anteriores, ContinuacaoDoHistorico? continuacao, bool expandir, CancellationToken cancelar)
    {
        var lida = await (revisao is null
            ? leitor.FotografarELerPaginaAsync(Projeto.Caminho, escopo, merges, LimiteInicial, anteriores, continuacao, cancelar)
            : leitor.LerPaginaAsync(revisao, LimiteInicial, anteriores, continuacao, cancelar));
        return lida.Mapear(pagina =>
        {
            List<CommitLinha> commits = pagina.Reiniciou ? [.. pagina.Commits] : [.. anteriores, .. pagina.Commits];
            return new HistoricoLido(leitura, commits, new IndiceCommits(commits), GrafoDeCommits.Montar(commits, cancelar),
                pagina.Continuacao is not null, new(pagina, expandir));
        });
    }
}
