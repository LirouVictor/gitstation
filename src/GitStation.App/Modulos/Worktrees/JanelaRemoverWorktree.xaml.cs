using System.Windows;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Localizacao;
using GitStation.Core.Worktrees;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Worktrees;

public sealed record LinhaDaSituacao(SymbolRegular Icone, Brush? Cor, string Texto);

/// <summary>
/// Remover worktree com prévia: o que há na pasta, o destino das alterações (stash do repositório ou descartar) e, se pedir,
/// a branch local sai junto (com backup local quando ela tem commits que nenhuma outra tem). A remoção revalida tudo.
/// </summary>
public partial class JanelaRemoverWorktree : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.worktree-remover";
    PreviaDaRemocao? _previa;

    public JanelaRemoverWorktree(ContextoDeJanela contexto) : base(contexto) => InitializeComponent();

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeRemocao { Previa: var previa }) return;
        _previa = previa;
        var w = previa.Worktree;
        Pergunta.Text = Textos.Formatar("WorktreeRemoverPergunta", w.Nome);
        Local.Text = previa.Branch.Length > 0 ? $"{w.Caminho} · {previa.Branch}" : w.Caminho;
        Local.ToolTip = w.Caminho;
        Situacao.ItemsSource = Linhas(previa).ToList();
        PainelDasAlteracoes.Visibility = previa.TemAlteracoes ? Visibility.Visible : Visibility.Collapsed;
        ExplicacaoDoStash.Text = Textos.Formatar("WorktreeGuardarExplicacao", Mensagens.Formatar("WorktreeMensagemDoStash", w.Nome));
        ExplicacaoDoDescarte.Text = Textos.Formatar("WorktreeDescartarExplicacao", Plural.De(previa.Arquivos.Count, "WorktreeArquivos"));
        // Stash com operação pela metade é recusado pelo Core: aqui já começa em descartar, com o motivo no texto.
        if (previa.Operacao.Length > 0)
        {
            Guardar.IsEnabled = false;
            Guardar.ToolTip = Mensagens.Formatar("WorktreeOperacaoPelaMetade", previa.Operacao.ToLowerInvariant());
            Descartar.IsChecked = true;
        }
        PainelDaBranch.Visibility = previa.Branch.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ExcluirBranch.Content = Textos.Formatar("WorktreeExcluirBranch", previa.Branch);
        Atualizar();
    }

    IEnumerable<LinhaDaSituacao> Linhas(PreviaDaRemocao p)
    {
        LinhaDaSituacao Aviso(string texto) => new(SymbolRegular.Warning16, Cor("Tema.Amarelo"), texto);
        LinhaDaSituacao Ok(string texto) => new(SymbolRegular.CheckmarkCircle16, Cor("Tema.Verde"), texto);

        if (p.TemAlteracoes)
        {
            var partes = new List<string>();
            if (p.Alterados > 0) partes.Add(Plural.De(p.Alterados, "WorktreeAlterados"));
            if (p.NaoVersionados > 0) partes.Add(Plural.De(p.NaoVersionados, "WorktreeNaoVersionados"));
            yield return Aviso(string.Join(" · ", partes));
        }
        else
        {
            yield return Ok(Textos.Ler("WorktreeSemAlteracoes"));
        }
        if (p.CommitsNaoEnviados > 0)
            yield return Aviso(Textos.Formatar("WorktreeCommitsNaoEnviadosEm", Plural.De(p.CommitsNaoEnviados, "WorktreeCommitsNaoEnviados"), p.Branch));
        else if (p.Branch.Length > 0)
            yield return Ok(Textos.Ler("WorktreeTudoEnviado"));
        yield return p.Operacao.Length > 0
            ? new(SymbolRegular.ErrorCircle16, Cor("Tema.Vermelho"), Mensagens.Formatar("WorktreePelaMetade", p.Operacao.ToLowerInvariant()))
            : Ok(Textos.Ler("WorktreeNadaPelaMetade"));
    }

    Brush? Cor(string chave) => TryFindResource(chave) as Brush;

    void AoEscolher(object sender, RoutedEventArgs e) => Atualizar();

    void Atualizar()
    {
        if (_previa is null || Confirmar is null) return;
        var descartar = Descartar.IsChecked == true && _previa.TemAlteracoes;
        Confirmar.Content = Textos.Ler(!_previa.TemAlteracoes ? "WorktreeRemover" : descartar ? "WorktreeDescartarERemover" : "WorktreeGuardarERemover");
        var excluir = ExcluirBranch.IsChecked == true;
        ExplicacaoDaBranch.Text = !excluir ? Textos.Ler("WorktreeBranchContinua")
            : _previa.CommitsSoNela > 0 ? Textos.Formatar("WorktreeBranchComBackup", Plural.De(_previa.CommitsSoNela, "WorktreeCommits"), "backup/worktree-" + _previa.Worktree.Nome)
            : Textos.Ler("WorktreeBranchSemBackup");
        ExplicacaoDaBranch.SetResourceReference(ForegroundProperty, excluir && _previa.CommitsSoNela > 0 ? "Tema.Amarelo" : "Tema.TextoFraco");
    }

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        if (_previa is null) return;
        var destino = Descartar.IsChecked == true ? DestinoDasAlteracoes.Descartar : DestinoDasAlteracoes.Stash;
        Resultado = new OpcoesDeRemocao(destino, ExcluirBranch.IsChecked == true && _previa.Branch.Length > 0);
        Close();
    }
}
