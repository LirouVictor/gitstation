using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Configuracoes;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Operacoes.Fetch;
using GitStation.Core.Operacoes.Pull;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed record PedidoDeCheckout(IReadOnlyList<string> Sugestoes, IReadOnlyList<string> Projetos, bool AlinhamentoAtivo = false);

public sealed record PedidoDeStash(IReadOnlyList<PendenciaDeStash> Pendencias);

public sealed record PedidoDeStashPop(IReadOnlyList<EntradaDeStash> Entradas, bool Manter, IReadOnlyList<Projeto> Projetos);

/// <summary>
/// As ações Git da janela: pergunta o que falta (branch, nomes de stash…) por diálogo e entrega a operação ao coordenador.
/// A lógica de cada operação continua no Core; aqui só há o encadeamento tela, operação e aviso.
/// </summary>
public sealed class AcoesGit(
    IProjetos projetos, CoordenadorDeOperacoes coordenador, SaidaDeOperacoes saida, IServicoDeJanelas janelas,
    FetchEmLote fetch, PullEmLote pull, SyncEmLote sync, CheckoutEmLote checkout, StashEmLote stash, StashPopEmLote stashPop,
    SugestoesDeBranches sugestoes, PullComRebaseEmLote pullComRebase, ServicoDeConfiguracoes configuracoes, Diff.Conflito.JanelaConflito.Fabrica conflitos)
{
    public const string JanelaDeCheckout = "git.dialogo-checkout";
    public const string JanelaDeStash = "git.dialogo-stash";
    public const string JanelaDeStashPop = "git.dialogo-stash-pop";

    /// <summary>Texto curto para o aviso do canto (título, mensagem, grave?).</summary>
    public event Action<string, string, bool>? Aviso;

    /// <summary>Aviso do canto (e linha na Saída) para ações que não passam por uma operação em lote.</summary>
    public void Avisar(string titulo, string texto, bool grave) => Aviso?.Invoke(titulo, texto, grave);

    public Task FetchAsync() => Proteger(() => Rodar(fetch, new OpcoesDeFetch()));

    public Task PullComRebaseAsync() => Proteger(() => Rodar(pullComRebase, new OpcoesDePullComRebase()));

    public Task PullAsync() => Proteger(() => Rodar(pull, new OpcoesDePull()));

    public Task SyncAsync() => Proteger(() => Rodar(sync, new OpcoesDeSync()));

    /// <summary>Checkout direto de uma branch já escolhida (botão direito na tela de branches), sem o diálogo.</summary>
    public Task CheckoutParaAsync(string branch) => Proteger(() => Rodar(checkout, new OpcoesDeCheckout(branch), AoTerminarCheckout));

    /// <summary>Checkout num projeto só, recusado porque a branch está aberta em outra worktree: a pasta e a branch.</summary>
    public event Action<string, string>? BranchAbertaEmWorktree;

    void AoTerminarCheckout(ResumoDoLote<ResultadoDeCheckout> resumo)
    {
        if (resumo.Itens is [{ Resultado.Dados.AbertaEm: { } aberta }]) BranchAbertaEmWorktree?.Invoke(aberta.Caminho, aberta.Branch);
    }

    public Task CheckoutAsync() => Proteger(async () =>
    {
        var marcados = projetos.Marcados;
        if (marcados.Count == 0 || coordenador.EmAndamento) return;
        var nomes = await sugestoes.BasesAsync(marcados);
        var regra = configuracoes.Atual.RegraDeCheckout;
        var alinhamentoAtivo = regra.Ligada && marcados.Any(p => regra.DaOrigem(p.Nome) is not null);
        var pedido = new PedidoDeCheckout(nomes, [.. marcados.Select(p => p.Nome)], alinhamentoAtivo);
        if (await janelas.AbrirDialogoAsync(JanelaDeCheckout, pedido) is OpcoesDeCheckout opcoes)
            await Rodar(checkout, opcoes, AoTerminarCheckout);
    });

    public Task StashAsync() => Proteger(async () =>
    {
        if (projetos.Marcados.Count == 0 || coordenador.EmAndamento) return;
        var pendencias = await stash.ListarPendenciasAsync(projetos.Marcados);
        if (pendencias.Count == 0)
        {
            saida.Escrever(Textos.Ler("OperacaoStashOsProjetosMarcadosNaoTem"), TipoDeLinha.Aviso);
            Aviso?.Invoke("Stash", Textos.Ler("OperacaoOsProjetosMarcadosNaoTemAlteracoes"), false);
            return;
        }

        if (await janelas.AbrirDialogoAsync(JanelaDeStash, new PedidoDeStash(pendencias)) is OpcoesDeStash opcoes) await Rodar(stash, opcoes);
    });

    public Task StashApplyAsync() => AbrirStashesAsync(manter: true);

    public Task StashPopAsync() => AbrirStashesAsync(manter: false);

    /// <summary>Cartão "Stashes" da lateral: a lista de stashes só daquele projeto, aplicando sem remover da pilha.</summary>
    public Task VerStashesDoProjetoAsync(Projeto projeto) => AbrirStashesAsync(manter: true, [projeto]);

    Task AbrirStashesAsync(bool manter, IReadOnlyList<Projeto>? alvo = null) => Proteger(async () =>
    {
        var selecionados = alvo ?? [.. projetos.Marcados];
        if (selecionados.Count == 0 || coordenador.EmAndamento) return;
        var entradas = await stashPop.ListarAsync(selecionados);
        if (entradas.Count == 0)
        {
            saida.Escrever(Textos.Ler("OperacaoStashOsProjetosMarcadosNaoTem2"), TipoDeLinha.Aviso);
            Aviso?.Invoke("Stash", Textos.Ler("OperacaoOsProjetosMarcadosNaoTemStash"), false);
            return;
        }

        if (await janelas.AbrirDialogoAsync(JanelaDeStashPop, new PedidoDeStashPop(entradas, manter, selecionados)) is OpcoesDeStashPop opcoes)
            await Rodar(stashPop, opcoes with
            {
                AbrirConflitosAsync = projeto => conflitos.AbrirAsync(projeto.Caminho, System.Windows.Application.Current.MainWindow),
            });
    });

    public async Task Rodar<TOpcoes, TResultado>(OperacaoEmLote<TOpcoes, TResultado> operacao, TOpcoes opcoes,
        Action<ResumoDoLote<TResultado>>? aoReceberResumo = null)
    {
        var resultado = await coordenador.ExecutarAsync(operacao, opcoes);
        if (resultado is null) Aviso?.Invoke(operacao.Nome, Textos.Ler("OperacaoJaHaUmaOperacaoEmAndamento"), false);
        else if (resultado.EhOk) aoReceberResumo?.Invoke(resultado.Valor);
        else if (resultado.Erro != Erro.Cancelado) Aviso?.Invoke(operacao.Nome, resultado.Erro.ToString(), true);
    }

    // O comando da pílula é assíncrono: exceção solta derrubaria o app, então vai para a Saída.
    public async Task Proteger(Func<Task> acao)
    {
        try
        {
            await acao();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            saida.Escrever(Textos.Formatar("OperacaoFalhaInesperadaDetalhe", ex.Message), TipoDeLinha.Erro);
            Aviso?.Invoke(Textos.Ler("OperacaoFalhaInesperada"), ex.Message, true);
        }
    }
}
