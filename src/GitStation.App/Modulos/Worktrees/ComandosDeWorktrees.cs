using GitStation.App.Localizacao;
using GitStation.Core.Comandos;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Modulos.Worktrees;

/// <summary>Worktrees no catálogo (pílula Branch, paleta Ctrl+K): nova no projeto marcado, nova e remover nos marcados.</summary>
public sealed class ComandosDeWorktreesModulo(IServiceProvider servicos, IProjetos projetos, CoordenadorDeOperacoes coordenador) : IModulo
{
    public string Nome => "Worktrees";

    public void Registrar(ICatalogoDeComandos catalogo)
    {
        AcoesDeWorktrees Acoes() => servicos.GetRequiredService<AcoesDeWorktrees>();
        bool Livre() => !coordenador.EmAndamento;

        catalogo.Adicionar(new Comando("git.worktree-lote", Textos.Ler("ComandoNovaWorktreeNosMarcados"), _ => Acoes().NovaEmLoteAsync(), "Git",
            "FolderLink", Habilitado: () => Livre() && projetos.Marcados.Count > 0));
        catalogo.Adicionar(new Comando("git.worktree-remover-lote", Textos.Ler("ComandoRemoverWorktreesMarcadas"), _ => Acoes().RemoverEmLoteAsync(), "Git",
            "FolderProhibited", Habilitado: () => Livre() && projetos.Marcados.Any(p => p.EhWorktree)));
        catalogo.Adicionar(new Comando("projeto.worktree-nova", Textos.Ler("ComandoNovaWorktreeDoProjetoMarcado"),
            _ => Acoes().NovaAsync(new PedidoDaNovaWorktree(projetos.Marcados[0])), "Projeto", "FolderAdd",
            Habilitado: () => Livre() && projetos.Marcados.Count == 1));
    }
}
