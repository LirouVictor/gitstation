using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Localizacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Worktrees na grade: a linha do principal ganha a etiqueta "N worktrees", que recolhe e expande as linhas das worktrees logo
/// abaixo dela (recuadas, com as mesmas colunas). Worktree sem o principal no app fica solta, com "worktree de X".
/// </summary>
public sealed partial class ItemDeProjeto
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemWorktrees), nameof(TextoDasWorktrees), nameof(DicaDasWorktrees))]
    int _quantidadeDeWorktrees;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDasWorktrees))]
    bool _worktreesExpandidas = true;

    [ObservableProperty]
    bool _bloqueada;

    /// <summary>Linha de worktree sob o principal (recuada); a solta não é.</summary>
    public bool EhWorktree { get; init; }

    /// <summary>Worktree cujo principal não está no app.</summary>
    public bool EhWorktreeSolta => !EhWorktree && Projeto.EhWorktree;

    public bool TemWorktrees => QuantidadeDeWorktrees > 0;

    public string TextoDasWorktrees => Core.Plural.De(QuantidadeDeWorktrees, "Worktrees");

    public string TextoDeWorktreeDe => EhWorktreeSolta ? Textos.Formatar("GradeWorktreeDe", System.IO.Path.GetFileName(Projeto.WorktreeDe)) : "";

    public string DicaDeWorktreeDe => EhWorktreeSolta ? Textos.Formatar("GradeWorktreeDeDica", Projeto.WorktreeDe) : "";

    public string DicaDasWorktrees => $"{TextoDasWorktrees} · {Textos.Ler(WorktreesExpandidas ? "GradeRecolherWorktrees" : "GradeExpandirWorktrees")}";

    partial void OnWorktreesExpandidasChanged(bool value) => OnPropertyChanged(nameof(DicaDasWorktrees));
}
