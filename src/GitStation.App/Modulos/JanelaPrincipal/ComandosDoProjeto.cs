using GitStation.App.Localizacao;
using GitStation.Core.Comandos;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// O que o botão direito faz num projeto, também na paleta Ctrl+K: age sobre o único projeto marcado.
/// <see cref="AcoesDoProjeto"/> vem tarde (pelo <see cref="IServiceProvider"/>) porque ele mesmo lê o catálogo.
/// </summary>
public sealed class ComandosDoProjetoModulo(IServiceProvider servicos, IProjetos projetos, CoordenadorDeOperacoes coordenador) : IModulo
{
    public const string IdDoDiffDosMarcados = "git.diff-marcados";

    public string Nome => "ProjetoMarcado";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        AcoesDoProjeto Acoes() => servicos.GetRequiredService<AcoesDoProjeto>();
        bool UmSo() => !coordenador.EmAndamento && projetos.Marcados.Count == 1;

        void Projeto(string id, string texto, string icone, Func<AcoesDoProjeto, Projeto, Task> acao) =>
            catalogo.Adicionar(new Comando(id, texto, _ => acao(Acoes(), projetos.Marcados[0]), "Projeto", icone, Habilitado: UmSo));

        Projeto("projeto.comparar-branches", Textos.Ler("BranchesCompararAtual"), "ArrowSwap", (a, p) => Sincrono(() => a.CompararBranches(p)));
        Projeto("projeto.branches", Textos.Ler("ComandoBranchesLocaisDoProjetoMarcado"), "BranchFork", (a, p) => Sincrono(() => a.AbrirBranches(p)));
        Projeto("projeto.diff", Textos.Ler("ComandoVerDiffDasAlteracoesDoProjetoMarcado"), "DocumentSplitHint", (a, p) => a.VerDiffAsync(p));
        catalogo.Adicionar(new Comando(IdDoDiffDosMarcados, Textos.Ler("ComandoDiffDosProjetosMarcados"), _ => Acoes().VerDiffDosMarcadosAsync(),
            "Mais", "DocumentSplitHint", Habilitado: () => projetos.Marcados.Count > 0));
        Projeto("projeto.explorar", Textos.Ler("ComandoExplorarORepositorioDoProjetoMarcado"), "DocumentSearch", (a, p) => Sincrono(() => a.Explorar(p)));
        Projeto("projeto.reflog", Textos.Ler("ComandoReflogDoProjetoMarcado"), "Timeline", (a, p) => Sincrono(() => a.Explorar(p, reflog: true)));
        Projeto("projeto.reset", Textos.Ler("ComandoResetDoProjetoMarcadoParaUmCommit"), "ArrowReset", (a, p) => a.ResetAsync(p));
        Projeto("projeto.rebase-interativo", Textos.Ler("ComandoRebaseInterativoNoProjetoMarcado"), "ArrowRepeatAll", (a, p) => a.Avancadas.RebaseAsync(p));
        Projeto("projeto.bisect", Textos.Ler("ComandoBisectNoProjetoMarcado"), "Search", (a, p) => a.Avancadas.BisectAsync(p));
        Projeto("projeto.worktrees", Textos.Ler("ComandoWorktreesDoProjetoMarcado"), "FolderLink", (a, p) => a.Worktrees.AbrirJanelaAsync(p));
        Projeto("projeto.pasta", Textos.Ler("ComandoAbrirAPastaDoProjetoMarcado"), "FolderOpen", (a, p) => a.AbrirPastaAsync(p));
        Projeto("projeto.terminal", Textos.Ler("ComandoAbrirTerminalNoProjetoMarcado"), "WindowConsole", (a, p) => a.AbrirTerminalAsync(p));

        // Merge, rebase, cherry-pick ou revert pela metade no projeto marcado.
        bool EmAndamento() => UmSo() && OperacaoEmAndamento.Detectar(projetos.Marcados[0].Caminho).Length > 0;
        void Controle(string id, string texto, string icone, PassoDaOperacao passo) =>
            catalogo.Adicionar(new Comando(id, texto, _ => Acoes().ControlarEmAndamentoAsync(projetos.Marcados[0], passo), "Projeto", icone, Habilitado: EmAndamento));
        Controle("projeto.em-andamento-continuar", Textos.Ler("ComandoContinuarOuConcluirOMergeRebaseCherry"), "Play", PassoDaOperacao.Continuar);
        Controle("projeto.em-andamento-abortar", Textos.Ler("ComandoAbortarOMergeRebaseCherryPickEm"), "DismissCircle", PassoDaOperacao.Abortar);
    }

    static Task Sincrono(Action acao)
    {
        acao();
        return Task.CompletedTask;
    }
}
