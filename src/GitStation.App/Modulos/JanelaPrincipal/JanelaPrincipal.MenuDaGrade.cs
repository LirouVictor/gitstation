using GitStation.App.Localizacao;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Estado;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Botão direito da grade e teclado da grade.</summary>
public partial class JanelaPrincipal
{
    // "Ir para a worktree": seleciona a linha (expandindo o principal). Uma worktree recém-criada só entra na grade quando a
    // releitura do fim da operação termina, então tenta de novo algumas vezes.
    void IrParaPasta(string pasta) => IrParaPasta(pasta, 6);

    void AoBranchAbertaEmWorktree(string pasta, string branch) => _doProjeto.Worktrees.OferecerIrParaAsync(pasta, branch).SemEsperar();

    void IrParaPasta(string pasta, int tentativas)
    {
        if (_modelo.Grade.MostrarPasta(pasta) is { } item)
        {
            Grade.SelectedItem = item;
            Grade.ScrollIntoView(item);
            return;
        }
        if (tentativas <= 0) return;
        var espera = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        espera.Tick += (_, _) =>
        {
            espera.Stop();
            IrParaPasta(pasta, tentativas - 1);
        };
        espera.Start();
    }

    // Seta para baixo ou Enter na busca levam o foco para a grade (primeira linha se nada estava selecionado).
    void FocarGrade()
    {
        AplicarBuscaPendente();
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

    void AoMenuDoProjeto(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ItemDeProjeto item } botao) return;
        var menu = CriarMenuDoProjeto(item);
        menu.PlacementTarget = botao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    void AoAbrirMenuDaGrade(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && Ancestral<System.Windows.Controls.Primitives.DataGridColumnHeader>(origem) is not null)
        {
            PreencherMenuDoCabecalho(Grade.ContextMenu);
            return;
        }

        var item = e.OriginalSource is DependencyObject alvo ? Ancestral<DataGridRow>(alvo)?.Item as ItemDeProjeto : null;
        if (item is null && e.CursorLeft < 0) item = Grade.SelectedItem as ItemDeProjeto;
        if (item is null)
        {
            e.Handled = true;
            return;
        }

        PreencherMenuDoProjeto(Grade.ContextMenu, item);
    }

    /// <summary>O mesmo menu do botão direito, para a galeria.</summary>
    internal System.Windows.Controls.ContextMenu MenuDeExemplo(ItemDeProjeto item) => CriarMenuDoProjeto(item);

    System.Windows.Controls.ContextMenu CriarMenuDoProjeto(ItemDeProjeto item)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        PreencherMenuDoProjeto(menu, item);
        return menu;
    }

    void PreencherMenuDoProjeto(System.Windows.Controls.ContextMenu menu, ItemDeProjeto item)
    {
        menu.Items.Clear();
        var projeto = item.Projeto;
        Wpf.Ui.Controls.MenuItem Comando(string id, string nome) =>
            Entrada(nome, _doProjeto.IconeDoComando(id), () => _doProjeto.RodarSoNesteAsync(projeto, id).SemEsperar(), _doProjeto.MotivoDoComando(id));

        if (MenuEmAndamento(item) is { } emAndamento)
        {
            menu.Items.Add(emAndamento);
            menu.Items.Add(new Separator());
        }
        else if (item.Situacao?.Estado.Conflitos > 0)
        {
            menu.Items.Add(Resolver(item));
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(Entrada(Textos.Formatar("GradeVerDiffComFerramenta", _doProjeto.NomeDaFerramentaDeDiff), "DocumentSplitHint", () => _doProjeto.VerDiffAsync(projeto).SemEsperar()));
        menu.Items.Add(Entrada(Localizacao.Textos.Ler("VerHistorico"), "History", () => _doProjeto.AbrirHistorico(projeto)));
        menu.Items.Add(Entrada(Localizacao.Textos.Ler("ExplorarRepositorio"), "DocumentSearch", () => _doProjeto.Explorar(projeto)));
        menu.Items.Add(Entrada("Reflog", "Timeline", () => _doProjeto.Explorar(projeto, reflog: true)));
        menu.Items.Add(Entrada(Localizacao.Textos.Ler("BranchesLocais"), "BranchFork", () => _doProjeto.AbrirBranches(projeto)));
        menu.Items.Add(Entrada(Textos.Ler("BranchesCompararAtual"), "ArrowSwap", () => _doProjeto.CompararBranches(projeto)));
        var ordem = Submenu(Textos.Ler("ComandoPosicaoNaLista"), "ArrowSort");
        ordem.Items.Add(Entrada(Textos.Ler("ComandoMoverParaOInicio"), "ArrowUp", () => _modelo.Grade.MoverProjeto(item, MovimentoDeProjeto.Inicio)));
        ordem.Items.Add(Entrada(Textos.Ler("ComandoSubirUmaPosicao"), "ArrowUp", () => _modelo.Grade.MoverProjeto(item, MovimentoDeProjeto.Cima)));
        ordem.Items.Add(Entrada(Textos.Ler("ComandoDescerUmaPosicao"), "ArrowDown", () => _modelo.Grade.MoverProjeto(item, MovimentoDeProjeto.Baixo)));
        ordem.Items.Add(Entrada(Textos.Ler("ComandoMoverParaOFim"), "ArrowDown", () => _modelo.Grade.MoverProjeto(item, MovimentoDeProjeto.Fim)));
        menu.Items.Add(ordem);
        menu.Items.Add(new Separator());

        // Submenus: o menu inteiro passava da altura de uma tela de notebook e cortava o submenu Copiar.
        var git = Submenu(Textos.Ler("ComandoFetchPullCommitPush"), "ArrowSync");
        foreach (var (id, nome) in AcoesDoProjeto.SoNeste) git.Items.Add(Comando(id, nome));
        git.Items.Add(Comando("git.amend", Localizacao.Textos.Ler("AmendMenu")));
        git.Items.Add(Comando("git.remotos", Localizacao.Textos.Ler("RemotosMenu")));
        git.Items.Add(Comando("ferramentas.tags-divergentes", Textos.Ler("ComandoAtualizarTagsDivergentes")));
        menu.Items.Add(git);

        var desfazer = Submenu(Textos.Ler("ComandoDesfazerEDescartar"), "ArrowUndo");
        desfazer.Items.Add(Comando("git.revert", Localizacao.Textos.Ler("ReverterMenu")));
        desfazer.Items.Add(Entrada(Textos.Ler("ComandoResetParaUmCommit"), "ArrowReset", () => _doProjeto.ResetAsync(projeto).SemEsperar(), _doProjeto.MotivoParaMarcar));
        desfazer.Items.Add(Comando("ferramentas.git-doctor", Textos.Ler("ComandoGitDoctorDescartarAlteracoesLocais")));
        menu.Items.Add(desfazer);

        var avancado = Entrada(Textos.Ler("ComandoGitAvancado"), "WindowDevTools", () => { }, _doProjeto.MotivoParaMarcar);
        avancado.Items.Add(Entrada(Textos.Ler("ComandoRebaseInterativo"), "ArrowRepeatAll", () => _doProjeto.Avancadas.RebaseAsync(projeto).SemEsperar()));
        avancado.Items.Add(Entrada("Bisect…", "Search", () => _doProjeto.Avancadas.BisectAsync(projeto).SemEsperar()));
        avancado.Items.Add(Comando(Patch.JanelaAplicarPatch.IdDoComando, Textos.Ler("ComandoAplicarPatchMenu")));
        // Dentro do Git avançado: o primeiro nível tem de caber numa tela de 768 px (no máximo 16 itens).
        avancado.Items.Add(MenuDeWorktrees(item));
        menu.Items.Add(avancado);

        menu.Items.Add(new Separator());
        menu.Items.Add(Entrada(Textos.Ler("ComandoMarcarSoEsteProjeto"), "CheckboxChecked", () => _doProjeto.MarcarSo(projeto), _doProjeto.MotivoParaMarcar));
        menu.Items.Add(Entrada(Textos.Ler("InterfaceAbrirPasta"), "FolderOpen", () => _doProjeto.AbrirPastaAsync(projeto).SemEsperar()));
        menu.Items.Add(Entrada(Textos.Ler("ComandoAbrirTerminal"), "WindowConsole", () => _doProjeto.AbrirTerminalAsync(projeto).SemEsperar()));
        menu.Items.Add(Entrada(Textos.Ler("ComandoDefinirOOriginDestaBranch"), "Link", () => _doProjeto.DefinirOriginAsync(projeto).SemEsperar(), _doProjeto.MotivoDoComando("ferramentas.definir-origin")));

        var copiar = Submenu(Textos.Ler("Copiar"), "Copy");
        copiar.Items.Add(Entrada(Textos.Ler("ComandoCaminho"), "Copy", () => _doProjeto.CopiarCaminho(projeto)));
        copiar.Items.Add(Entrada(Textos.Ler("ComandoNomeDaBranch"), "Copy", () => _doProjeto.CopiarAsync(projeto, TipoDeCopia.Branches).SemEsperar()));
        copiar.Items.Add(Entrada(Textos.Ler("ComandoHashDoCommitAtual"), "Copy", () => _doProjeto.CopiarAsync(projeto, TipoDeCopia.Hashes).SemEsperar()));
        copiar.Items.Add(Entrada(Textos.Ler("ComandoLinkParaAbrirOPRDaBranch"), "Copy", () => _doProjeto.CopiarAsync(projeto, TipoDeCopia.LinksDePr).SemEsperar()));
        copiar.Items.Add(Entrada(Textos.Ler("ComandoURLDoRepositorio"), "Copy", () => _doProjeto.CopiarAsync(projeto, TipoDeCopia.UrlsDosRepositorios).SemEsperar()));
        menu.Items.Add(copiar);
    }

    Wpf.Ui.Controls.MenuItem Resolver(ItemDeProjeto item) =>
        Entrada(Textos.Ler("ComandoResolverConflitos"), "DocumentSplitHint", () => ResolverAsync(item).SemEsperar());

    async Task ResolverAsync(ItemDeProjeto item)
    {
        await _doProjeto.ResolverConflitosAsync(item.Projeto);
        await _modelo.Grade.LerAsync([item.Projeto]);
    }

    void AoVerProcessos(object sender, RoutedEventArgs e)
    {
        _modelo.Grade.LerAsync().SemEsperar();
        var menu = new System.Windows.Controls.ContextMenu
        {
            PlacementTarget = Processos,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        void Atualizar(object? origem, System.ComponentModel.PropertyChangedEventArgs evento)
        {
            if (evento.PropertyName is nameof(GradeDeProjetosViewModel.Lendo) or nameof(JanelaPrincipalViewModel.EmOperacao)
                or nameof(JanelaPrincipalViewModel.Mensagem) or nameof(JanelaPrincipalViewModel.BuscandoFetch))
                PreencherProcessos(menu);
        }
        _modelo.Grade.PropertyChanged += Atualizar;
        _modelo.PropertyChanged += Atualizar;
        menu.Closed += (_, _) =>
        {
            _modelo.Grade.PropertyChanged -= Atualizar;
            _modelo.PropertyChanged -= Atualizar;
        };
        PreencherProcessos(menu);
        menu.IsOpen = true;
    }

    internal void PreencherProcessos(System.Windows.Controls.ContextMenu menu)
    {
        menu.Items.Clear();
        void Info(string texto) => menu.Items.Add(new Wpf.Ui.Controls.MenuItem { Header = texto, IsEnabled = false });
        if (_modelo.EmOperacao) Info(_modelo.Mensagem);
        if (_modelo.BuscandoFetch) Info(Textos.Ler("FetchAutomaticoConsultando"));
        if (_modelo.Grade.Lendo) Info(Textos.Ler("AtualizandoSituacao"));
        foreach (var item in _modelo.Grade.PendenciasGit)
        {
            var estado = item.Situacao!.Estado;
            var entrada = MenuEmAndamento(item);
            if (entrada is null && estado.Conflitos > 0) entrada = Resolver(item);
            if (entrada is null)
            {
                if (estado.Falha.Length > 0) Info($"{item.Projeto.Nome} · {estado.Falha}");
                continue;
            }
            entrada.Header = $"{item.Projeto.Nome} · {entrada.Header}";
            entrada.ToolTip = item.Caminho;
            entrada.IsEnabled = !_modelo.EmOperacao;
            menu.Items.Add(entrada);
        }
        if (menu.Items.Count == 0) Info(Textos.Ler("GradeSemProcessos"));
    }

    /// <summary>
    /// Rebase, cherry-pick, revert ou merge pela metade: fica no topo do menu, porque trava as outras operações do projeto.
    /// Antes só o rebase tinha saída aqui; um merge em conflito não tinha como ser abortado pelo app.
    /// </summary>
    Wpf.Ui.Controls.MenuItem? MenuEmAndamento(ItemDeProjeto item)
    {
        var projeto = item.Projeto;
        var tipo = OperacoesEmAndamento.Tipo(OperacaoEmAndamento.Detectar(projeto.Caminho));
        if (tipo == TipoEmAndamento.Nenhuma) return null;
        var nome = OperacoesEmAndamento.Nome(tipo);
        var menu = Submenu(Textos.Formatar("GradeOperacaoEmAndamento", nome), "Warning");
        menu.Items.Add(Resolver(item));
        menu.Items.Add(Entrada(tipo == TipoEmAndamento.Merge ? Textos.Ler("GradeConcluirMerge") : Textos.Formatar("GradeContinuarOperacao", nome.ToLowerInvariant()), "Play",
            () => _doProjeto.ControlarEmAndamentoAsync(projeto, PassoDaOperacao.Continuar).SemEsperar(), _doProjeto.MotivoParaMarcar));
        if (OperacoesEmAndamento.PodePular(tipo))
            menu.Items.Add(Entrada(Textos.Ler("ComandoPularEsteCommit"), "Next", () => _doProjeto.ControlarEmAndamentoAsync(projeto, PassoDaOperacao.Pular).SemEsperar(), _doProjeto.MotivoParaMarcar));
        menu.Items.Add(Entrada(Textos.Formatar("GradeAbortarOperacao", nome.ToLowerInvariant()), "DismissCircle",
            () => _doProjeto.ControlarEmAndamentoAsync(projeto, PassoDaOperacao.Abortar).SemEsperar(), _doProjeto.MotivoParaMarcar));
        return menu;
    }

    // Worktree: as ações dela e o principal; principal: nova worktree e a janela; worktree solta: trazer o principal para o app.
    Wpf.Ui.Controls.MenuItem MenuDeWorktrees(ItemDeProjeto item)
    {
        var projeto = item.Projeto;
        var worktrees = _doProjeto.Worktrees;
        var menu = Submenu("Worktrees", "FolderLink");
        menu.Items.Add(Entrada(Textos.Ler("WorktreeNovaReticencias"), "FolderAdd",
            () => worktrees.NovaAsync(new Worktrees.PedidoDaNovaWorktree(projeto)).SemEsperar(), _doProjeto.MotivoParaMarcar));
        menu.Items.Add(Entrada(Textos.Ler("WorktreeGerenciar"), "FolderLink", () => worktrees.AbrirJanelaAsync(projeto).SemEsperar()));
        if (!projeto.EhWorktree) return menu;
        menu.Items.Add(new Separator());
        if (worktrees.Editor.Existe)
            menu.Items.Add(Entrada(Textos.Ler("WorktreeAbrirNoEditor"), "Code", () => worktrees.AbrirNoEditorAsync(projeto.Caminho).SemEsperar()));
        if (item.EhWorktreeSolta)
            menu.Items.Add(Entrada(Textos.Formatar("WorktreeAdicionarPrincipal", System.IO.Path.GetFileName(projeto.WorktreeDe)), "FolderAdd",
                () => worktrees.AdicionarPrincipalAsync(projeto).SemEsperar()));
        else
            menu.Items.Add(Entrada(Textos.Ler("WorktreeIrParaPrincipal"), "ArrowUp", () => worktrees.IrPara(projeto.WorktreeDe)));
        menu.Items.Add(Entrada(Textos.Ler("WorktreeRemoverReticencias"), "Delete",
            () => worktrees.RemoverAsync(worktrees.PrincipalDe(projeto), projeto.Caminho).SemEsperar(), item.Bloqueada ? GitStation.Core.Localizacao.Mensagens.Ler("WorktreeBloqueadaNaoRemove") : _doProjeto.MotivoParaMarcar));
        return menu;
    }

    static Wpf.Ui.Controls.MenuItem Submenu(string texto, string icone) =>
        new() { Header = texto, Icon = new SymbolIcon(FabricaDeComandos.Icone(icone)) };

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
