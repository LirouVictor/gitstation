using System.Windows;
using System.Windows.Controls;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.JanelaPrincipal;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Botão direito num commit do histórico: reescrever só ele (mensagem, squash, descartar) ou abrir o rebase a partir dali.</summary>
public partial class JanelaCherryPick
{
    void AoAbrirMenuDoCommit(object sender, ContextMenuEventArgs e)
    {
        if (!_soConsulta || sender is not DataGrid { DataContext: PainelDeHistorico painel, ContextMenu: { } menu } grade
            || grade.SelectedItems.Count != 1 || painel.Selecionada is not { } linha)
        {
            e.Handled = true;
            return;
        }
        var hash = linha.Commit.Hash;
        menu.Items.Clear();
        menu.Items.Add(new MenuItem { Header = Textos.Ler("RebaseAtalhoReescrever"), IsEnabled = false });
        menu.Items.Add(Item("RebaseAtalhoEditarMensagem", () => Atalho(painel, hash, AtalhoDeRebase.EditarMensagem)));
        menu.Items.Add(Item("RebaseAtalhoSquashComAnterior", () => Atalho(painel, hash, AtalhoDeRebase.SquashComAnterior)));
        menu.Items.Add(Item("RebaseAtalhoDescartar", () => Atalho(painel, hash, AtalhoDeRebase.Descartar)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("RebaseAtalhoAPartirDaqui", () => _avancadas.RebaseAsync(painel.Projeto, hash, _modelo.CarregarAsync).SemEsperar()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("WorktreeNovaAPartirDaqui", () => _worktrees.NovaAsync(new Worktrees.PedidoDaNovaWorktree(painel.Projeto, Base: hash)).SemEsperar()));
    }

    void Atalho(PainelDeHistorico painel, string hash, AtalhoDeRebase atalho) =>
        _avancadas.AtalhoDeRebaseAsync(painel.Projeto, hash, atalho, _modelo.CarregarAsync).SemEsperar();

    static MenuItem Item(string chave, Action acao)
    {
        var item = new MenuItem { Header = Textos.Ler(chave) };
        item.Click += (_, _) => acao();
        return item;
    }
}
