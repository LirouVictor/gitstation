using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.Rebase;
using GitStation.Core.Estado;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Botão direito da grade, teclado da grade e da busca de projetos (as mesmas decisões do Git Manager).</summary>
public partial class JanelaPrincipal
{
    // Busca: Esc limpa; Seta para baixo ou Enter levam o foco para a grade (primeira linha se nada estava selecionado).
    void AoTeclaNaBusca(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when CampoDeBusca.Text.Length > 0:
                _modelo.Grade.LimparBusca();
                e.Handled = true;
                break;
            case Key.Down or Key.Enter:
                FocarGrade();
                e.Handled = true;
                break;
        }
    }

    void FocarGrade()
    {
        if (Grade.Items.Count == 0) return;
        if (Grade.SelectedItem is null) Grade.SelectedIndex = 0;
        Grade.ScrollIntoView(Grade.SelectedItem);
        if (Grade.ItemContainerGenerator.ContainerFromItem(Grade.SelectedItem) is DataGridRow linha) linha.Focus();
        else Grade.Focus();
    }

    // Espaço marca ou desmarca a linha selecionada (só quando o foco está na linha, para não brigar com a caixa da célula).
    void AoTeclaNaGrade(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.OriginalSource is not (DataGridRow or DataGridCell) || Grade.SelectedItem is not ItemDeProjeto item) return;
        item.Marcado = !item.Marcado;
        e.Handled = true;
    }

    // Botão direito seleciona a linha sob o cursor sem mexer nas marcações.
    void AoCliqueDireitoNaGrade(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && Ancestral<DataGridRow>(origem) is { } linha)
        {
            linha.IsSelected = true;
            linha.Focus();
        }
    }

    void AoAbrirMenuDaGrade(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && Ancestral<System.Windows.Controls.Primitives.DataGridColumnHeader>(origem) is not null)
        {
            Grade.ContextMenu = CriarMenuDoCabecalho();
            return;
        }

        if (Grade.SelectedItem is not ItemDeProjeto item)
        {
            e.Handled = true;
            return;
        }

        Grade.ContextMenu = CriarMenuDoProjeto(item);
    }

    /// <summary>O mesmo menu do botão direito, para a galeria.</summary>
    internal System.Windows.Controls.ContextMenu MenuDeExemplo(ItemDeProjeto item) => CriarMenuDoProjeto(item);

    System.Windows.Controls.ContextMenu CriarMenuDoProjeto(ItemDeProjeto item)
    {
        var projeto = item.Projeto;
        var menu = new System.Windows.Controls.ContextMenu();
        void AdicionarComando(string id, string nome, string icone) =>
            menu.Items.Add(Entrada(nome, icone, () => _ = _doProjeto.RodarSoNesteAsync(projeto, id), _doProjeto.MotivoDoComando(id)));

        menu.Items.Add(Entrada($"Ver diff das alterações ({_doProjeto.NomeDaFerramentaDeDiff})", "DocumentSplitHint", () => _ = _doProjeto.VerDiffAsync(projeto)));
        menu.Items.Add(Entrada("Ver histórico de commits", "History", () => _doProjeto.AbrirHistorico(projeto)));
        menu.Items.Add(Entrada("Explorar repositório", "FolderOpen", () => _doProjeto.Explorar(projeto)));
        menu.Items.Add(Entrada("Reflog", "History", () => _doProjeto.Explorar(projeto, reflog: true)));
        var avancado = Entrada("Git avançado", "BranchFork", () => { }, _doProjeto.MotivoParaMarcar);
        avancado.Items.Add(Entrada("Rebase interativo…", "ArrowSplit", () => _ = _doProjeto.Avancadas.RebaseAsync(projeto)));
        avancado.Items.Add(Entrada("Bisect…", "Search", () => _ = _doProjeto.Avancadas.BisectAsync(projeto)));
        avancado.Items.Add(Entrada("Worktrees…", "FolderOpen", () => _ = _doProjeto.Avancadas.WorktreesAsync(projeto)));
        menu.Items.Add(avancado);
        if (OperacaoEmAndamento.Detectar(projeto.Caminho) == "rebase em andamento")
        {
            var rebase = Entrada("Rebase em andamento", "ArrowRight", () => { }, _doProjeto.MotivoParaMarcar);
            rebase.Items.Add(Entrada("Resolver conflitos", "DocumentSplitHint", () => _doProjeto.ResolverConflitos(projeto)));
            rebase.Items.Add(Entrada("Continuar rebase", "ArrowRight", () => _ = _doProjeto.ControlarRebaseAsync(projeto, PassoDeRebase.Continuar)));
            rebase.Items.Add(Entrada("Pular commit", "ArrowRight", () => _ = _doProjeto.ControlarRebaseAsync(projeto, PassoDeRebase.Pular)));
            rebase.Items.Add(Entrada("Abortar rebase", "ArrowUndo", () => _ = _doProjeto.ControlarRebaseAsync(projeto, PassoDeRebase.Abortar)));
            menu.Items.Add(rebase);
        }
        menu.Items.Add(new Separator());
        foreach (var (id, nome) in AcoesDoProjeto.SoNeste)
            AdicionarComando(id, nome, "ArrowRight");

        menu.Items.Add(new Separator());
        AdicionarComando("git.revert", "Reverter commit...", "ArrowUndo");
        menu.Items.Add(Entrada("Reset para um commit...", "ArrowUndo", () => _ = _doProjeto.ResetAsync(projeto), _doProjeto.MotivoParaMarcar));
        AdicionarComando("ferramentas.git-doctor", "Descartar alterações locais...", "Wrench");

        menu.Items.Add(new Separator());
        menu.Items.Add(Entrada("Marcar só este projeto", "CheckboxChecked", () => _doProjeto.MarcarSo(projeto), _doProjeto.MotivoParaMarcar));
        menu.Items.Add(Entrada("Abrir pasta", "FolderOpen", () => _ = _doProjeto.AbrirPastaAsync(projeto)));
        menu.Items.Add(Entrada("Abrir terminal", "WindowConsole", () => _ = _doProjeto.AbrirTerminalAsync(projeto)));
        menu.Items.Add(Entrada("Definir o origin desta branch...", "Link", () => _ = _doProjeto.DefinirOriginAsync(projeto), _doProjeto.MotivoDoComando("ferramentas.definir-origin")));

        var copiar = new Wpf.Ui.Controls.MenuItem { Header = "Copiar", Icon = new SymbolIcon(FabricaDeComandos.Icone("Copy")) };
        copiar.Items.Add(Entrada("Caminho", "Copy", () => _doProjeto.CopiarCaminho(projeto)));
        copiar.Items.Add(Entrada("Nome da branch", "Copy", () => _ = _doProjeto.CopiarAsync(projeto, TipoDeCopia.Branches)));
        copiar.Items.Add(Entrada("Hash do commit atual", "Copy", () => _ = _doProjeto.CopiarAsync(projeto, TipoDeCopia.Hashes)));
        copiar.Items.Add(Entrada("Link para abrir o PR da branch", "Copy", () => _ = _doProjeto.CopiarAsync(projeto, TipoDeCopia.LinksDePr)));
        copiar.Items.Add(Entrada("URL do repositório", "Copy", () => _ = _doProjeto.CopiarAsync(projeto, TipoDeCopia.UrlsDosRepositorios)));
        menu.Items.Add(copiar);
        return menu;
    }

    static Wpf.Ui.Controls.MenuItem Entrada(string texto, string icone, Action acao, string? motivoSeApagado = null)
    {
        var entrada = new Wpf.Ui.Controls.MenuItem
        {
            Header = texto,
            Icon = new SymbolIcon(FabricaDeComandos.Icone(icone)),
            IsEnabled = motivoSeApagado is null,
            ToolTip = motivoSeApagado,
            Command = new RelayCommand(acao),
        };
        ToolTipService.SetShowOnDisabled(entrada, true);
        return entrada;
    }
}
