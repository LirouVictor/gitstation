using System.IO;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Localizacao;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Worktrees;

namespace GitStation.App.Modulos.Worktrees;

public sealed record EtiquetaDeWorktree(string Texto, TomDeCor Tom, string Dica = "");

/// <summary>Uma pasta na lista da janela Worktrees: nome, branch, rastreamento e as etiquetas de situação.</summary>
public sealed class LinhaDeWorktree
{
    public LinhaDeWorktree(WorktreeGit worktree, EstadoDoProjeto? estado)
    {
        Worktree = worktree;
        Estado = estado;
        PastaExiste = estado is not null && !worktree.Prunavel && Directory.Exists(worktree.Caminho);
        Etiquetas = [.. MontarEtiquetas()];
    }

    public WorktreeGit Worktree { get; }

    public EstadoDoProjeto? Estado { get; }

    public bool PastaExiste { get; }

    public string Nome => Worktree.Nome;

    public string Pasta => Worktree.Caminho;

    public bool Principal => Worktree.Principal;

    public bool Bloqueada => Worktree.Bloqueada;

    public string Branch => Worktree.Branch.Length > 0 ? Worktree.Branch
        : Textos.Formatar("WorktreeDetachedFormato", Worktree.Hash.Length > 7 ? Worktree.Hash[..7] : Worktree.Hash);

    public string Rastreio => Estado is not { TemUpstream: true } e ? ""
        : string.Join(" ", new[] { e.Ahead > 0 ? $"↑{e.Ahead}" : "", e.Behind > 0 ? $"↓{e.Behind}" : "" }.Where(t => t.Length > 0));

    public IReadOnlyList<EtiquetaDeWorktree> Etiquetas { get; }

    public int Alterados => (Estado?.Alteracoes ?? 0) + (Estado?.NaoVersionados ?? 0);

    IEnumerable<EtiquetaDeWorktree> MontarEtiquetas()
    {
        if (Principal) yield return new(Textos.Ler("WorktreeEtiquetaPrincipal"), TomDeCor.Azul);
        if (!PastaExiste)
        {
            yield return new(Textos.Ler("WorktreeEtiquetaSemPasta"), TomDeCor.Vermelho);
            yield break;
        }
        if (Alterados > 0) yield return new(Plural.De(Alterados, "WorktreeAlterados"), TomDeCor.Amarelo);
        if (Bloqueada) yield return new(Mensagens.Ler("WorktreeBloqueadaCurto"), TomDeCor.Neutro, Worktree.MotivoDoBloqueio);
        if (Estado is { Operacao.Length: > 0 } e) yield return new(Mensagens.Formatar("WorktreePelaMetade", e.Operacao.ToLowerInvariant()), TomDeCor.Vermelho);
    }

    /// <summary>A frase do aviso do detalhe (bloqueio, operação pela metade, pasta apagada); vazia se não há.</summary>
    public string Aviso
    {
        get
        {
            if (!PastaExiste) return Textos.Formatar("WorktreeAvisoSemPasta", Worktree.Branch.Length > 0 ? Worktree.Branch : Worktree.Hash);
            if (Bloqueada)
                return Worktree.MotivoDoBloqueio.Length > 0 ? Textos.Formatar("WorktreeAvisoBloqueadaMotivo", Worktree.MotivoDoBloqueio) : Textos.Ler("WorktreeAvisoBloqueada");
            if (Estado is { Operacao.Length: > 0 } e) return Textos.Formatar("WorktreeAvisoPelaMetade", e.Operacao.ToLowerInvariant());
            return "";
        }
    }

    public override string ToString() => Pasta;
}
