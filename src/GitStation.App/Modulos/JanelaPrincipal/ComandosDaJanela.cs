using GitStation.App.Localizacao;
using GitStation.Core.Comandos;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Pedidos da paleta e das pílulas que só a janela principal sabe atender (buscar, recolher a barra…).</summary>
public sealed class PedidosDaJanela
{
    public event Action<string>? Pedido;

    public void Pedir(string id) => Pedido?.Invoke(id);
}

/// <summary>
/// Registra no catálogo o que a janela principal oferece: as operações Git implementadas, os comandos da própria janela e,
/// apagados com a dica "Em breve", os que outros módulos ainda vão trazer (cada um substitui o seu quando existir).
/// </summary>
public sealed class ComandosDaJanelaModulo(AcoesGit acoes, PedidosDaJanela pedidos, CoordenadorDeOperacoes coordenador, IProjetos projetos) : IModulo
{
    public static readonly IReadOnlyList<string> EmBreve =
    [];

    public string Nome => "Janela principal";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        bool PodeOperar() => !coordenador.EmAndamento && projetos.Marcados.Count > 0;

        void Git(string id, string texto, Func<Task> acao, string icone, string? atalho = null) =>
            catalogo.Adicionar(new Comando(id, texto, _ => acao(), "Git", icone, atalho, Habilitado: PodeOperar));

        Git("git.fetch", Textos.Ler("ComandoFetchDosProjetosMarcados"), acoes.FetchAsync, "ArrowSync");
        Git("git.pull", Textos.Ler("ComandoPullDosProjetosMarcados"), acoes.PullAsync, "ArrowDownload");
        Git("git.pull-rebase", Textos.Ler("ComandoPullComRebase"), acoes.PullComRebaseAsync, "ArrowSortDownLines");
        Git(SyncEmLote.IdDaAcao, Textos.Formatar("ComandoSyncComDescricao", Textos.Ler("ComandoPullComStash")), acoes.SyncAsync, "ArrowSyncCircle");
        Git("git.checkout", Textos.Ler("ComandoCheckoutDeBranchOuTag"), acoes.CheckoutAsync, "ArrowSwap");
        Git("git.stash", Textos.Ler("ComandoStashComNomePorProjeto"), acoes.StashAsync, "Box");
        Git("git.stash-pop", "Stash pop", acoes.StashPopAsync, "BoxArrowUp");
        Git("git.stash-apply", Textos.Ler("ComandoVerStashesAplicarEManter"), acoes.StashApplyAsync, "BoxArrowUp");

        Janela(catalogo, "janela.atualizar", Textos.Ler("ComandoAtualizarSituacaoDosProjetos"), "ArrowClockwise", "F5");
        Janela(catalogo, "janela.buscar-projetos", Textos.Ler("ComandoBuscarProjetos"), "Search", "Ctrl+F");
        Janela(catalogo, "janela.barra-lateral", Textos.Ler("AlternarBarra"), "PanelLeft", "Ctrl+B");
        Janela(catalogo, "janela.saida", Textos.Ler("ComandoMostrarOuRecolherASaida"), "WindowConsole");
        Janela(catalogo, "janela.marcar-todos", Textos.Ler("ComandoMarcarTodosOsProjetos"), "CheckboxChecked", "Ctrl+A");
        Janela(catalogo, "janela.limpar-selecao", Textos.Ler("ComandoLimparASelecaoDeProjetos"), "Dismiss");
        Janela(catalogo, "projetos.gerenciar", Textos.Ler("ComandoGerenciarProjetosAdicionarOuRemover"), "FolderAdd");
        Janela(catalogo, "janela.fetch-automatico", Textos.Ler("ComandoLigarOuDesligarOFetchAutomatico"), "ArrowSync");
        Janela(catalogo, "janela.regra-checkout", Textos.Ler("ComandoLigarOuDesligarARegraDeCheckout"), "BranchCompare");
    }

    void Janela(ICatalogoDeComandos catalogo, string id, string texto, string icone, string? atalho = null) =>
        catalogo.Adicionar(new Comando(id, texto, _ =>
        {
            pedidos.Pedir(id);
            return Task.CompletedTask;
        }, "Janela", icone, atalho));

}
