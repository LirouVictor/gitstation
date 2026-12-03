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

    public string Nome => "Projeto marcado";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        AcoesDoProjeto Acoes() => servicos.GetRequiredService<AcoesDoProjeto>();
        bool UmSo() => !coordenador.EmAndamento && projetos.Marcados.Count == 1;

        void Projeto(string id, string texto, string icone, Func<AcoesDoProjeto, Projeto, Task> acao) =>
            catalogo.Adicionar(new Comando(id, texto, _ => acao(Acoes(), projetos.Marcados[0]), "Projeto", icone, Habilitado: UmSo));

        Projeto("projeto.branches", "Branches locais do projeto marcado…", "BranchFork", (a, p) => Sincrono(() => a.AbrirBranches(p)));
        Projeto("projeto.diff", "Ver diff das alterações do projeto marcado", "DocumentSplitHint", (a, p) => a.VerDiffAsync(p));
        catalogo.Adicionar(new Comando(IdDoDiffDosMarcados, "Diff dos projetos marcados", _ => Acoes().VerDiffDosMarcadosAsync(),
            "Mais", "DocumentSplitHint", Habilitado: () => projetos.Marcados.Count > 0));
        Projeto("projeto.explorar", "Explorar o repositório do projeto marcado", "FolderSearch", (a, p) => Sincrono(() => a.Explorar(p)));
        Projeto("projeto.reflog", "Reflog do projeto marcado", "Timeline", (a, p) => Sincrono(() => a.Explorar(p, reflog: true)));
        Projeto("projeto.reset", "Reset do projeto marcado para um commit…", "ArrowReset", (a, p) => a.ResetAsync(p));
        Projeto("projeto.rebase-interativo", "Rebase interativo no projeto marcado…", "ArrowRepeatAll", (a, p) => a.Avancadas.RebaseAsync(p));
        Projeto("projeto.bisect", "Bisect no projeto marcado…", "Search", (a, p) => a.Avancadas.BisectAsync(p));
        Projeto("projeto.worktrees", "Worktrees do projeto marcado…", "FolderLink", (a, p) => a.Avancadas.WorktreesAsync(p));
        Projeto("projeto.pasta", "Abrir a pasta do projeto marcado", "FolderOpen", (a, p) => a.AbrirPastaAsync(p));
        Projeto("projeto.terminal", "Abrir terminal no projeto marcado", "WindowConsole", (a, p) => a.AbrirTerminalAsync(p));

        // Merge, rebase, cherry-pick ou revert pela metade no projeto marcado.
        bool EmAndamento() => UmSo() && OperacaoEmAndamento.Detectar(projetos.Marcados[0].Caminho).Length > 0;
        void Controle(string id, string texto, string icone, PassoDaOperacao passo) =>
            catalogo.Adicionar(new Comando(id, texto, _ => Acoes().ControlarEmAndamentoAsync(projetos.Marcados[0], passo), "Projeto", icone, Habilitado: EmAndamento));
        Controle("projeto.em-andamento-continuar", "Continuar ou concluir o merge/rebase/cherry-pick em andamento", "Play", PassoDaOperacao.Continuar);
        Controle("projeto.em-andamento-abortar", "Abortar o merge/rebase/cherry-pick em andamento", "DismissCircle", PassoDaOperacao.Abortar);
    }

    static Task Sincrono(Action acao)
    {
        acao();
        return Task.CompletedTask;
    }
}
