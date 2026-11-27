using GitStation.Core.Comandos;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// O que o botão direito faz num projeto, também na paleta Ctrl+K: age sobre o único projeto marcado.
/// <see cref="AcoesDoProjeto"/> vem tarde (pelo <see cref="IServiceProvider"/>) porque ele mesmo lê o catálogo.
/// </summary>
public sealed class ComandosDoProjetoModulo(IServiceProvider servicos, IProjetos projetos, CoordenadorDeOperacoes coordenador) : IModulo
{
    public string Nome => "Projeto marcado";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        AcoesDoProjeto Acoes() => servicos.GetRequiredService<AcoesDoProjeto>();
        bool UmSo() => !coordenador.EmAndamento && projetos.Marcados.Count == 1;

        void Projeto(string id, string texto, string icone, Func<AcoesDoProjeto, Projeto, Task> acao) =>
            catalogo.Adicionar(new Comando(id, texto, _ => acao(Acoes(), projetos.Marcados[0]), "Projeto", icone, Habilitado: UmSo));

        Projeto("projeto.diff", "Ver diff das alterações do projeto marcado", "DocumentSplitHint", (a, p) => a.VerDiffAsync(p));
        Projeto("projeto.explorar", "Explorar o repositório do projeto marcado", "FolderSearch", (a, p) => Sincrono(() => a.Explorar(p)));
        Projeto("projeto.reflog", "Reflog do projeto marcado", "Timeline", (a, p) => Sincrono(() => a.Explorar(p, reflog: true)));
        Projeto("projeto.reset", "Reset do projeto marcado para um commit…", "ArrowReset", (a, p) => a.ResetAsync(p));
        Projeto("projeto.rebase-interativo", "Rebase interativo no projeto marcado…", "ArrowRepeatAll", (a, p) => a.Avancadas.RebaseAsync(p));
        Projeto("projeto.bisect", "Bisect no projeto marcado…", "Search", (a, p) => a.Avancadas.BisectAsync(p));
        Projeto("projeto.worktrees", "Worktrees do projeto marcado…", "FolderLink", (a, p) => a.Avancadas.WorktreesAsync(p));
        Projeto("projeto.pasta", "Abrir a pasta do projeto marcado", "FolderOpen", (a, p) => a.AbrirPastaAsync(p));
        Projeto("projeto.terminal", "Abrir terminal no projeto marcado", "WindowConsole", (a, p) => a.AbrirTerminalAsync(p));
    }

    static Task Sincrono(Action acao)
    {
        acao();
        return Task.CompletedTask;
    }
}
