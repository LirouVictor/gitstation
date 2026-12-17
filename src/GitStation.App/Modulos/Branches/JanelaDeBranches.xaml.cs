using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote;
using GitStation.Core;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;
using Wpf.Ui.Controls;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Branches;

/// <summary>Uma linha da tela de branches: a branch e o texto pronto para as colunas.</summary>
/// <param name="Worktree">Outra pasta (worktree) em que a branch está aberta; nula se só nesta ou em nenhuma.</param>
public sealed record LinhaDeBranch(BranchLocal Branch, WorktreeGit? Worktree = null)
{
    public string AbertaEm => Worktree is null ? "" : BranchesAbertas.NomeDaPasta(Worktree);
    public bool TemWorktree => Worktree is not null;

    public string Nome => Branch.Nome;
    public bool Atual => Branch.Atual;
    public FontWeight Peso => Atual ? FontWeights.Bold : FontWeights.Normal;
    public string Upstream => Branch.Upstream.Length > 0 ? Branch.Upstream : "—";
    public string Situacao => Branch.Situacao;
    public string Commit => Branch.Commit;
    public string Data => Branch.Data?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "";
    public DateTimeOffset DataOrdenavel => Branch.Data ?? DateTimeOffset.MinValue;
    public string Autor => Branch.Autor;
    public string Assunto => Branch.Assunto;

    public bool Corresponde(string filtro) =>
        filtro.Length == 0 || Nome.Contains(filtro, StringComparison.OrdinalIgnoreCase) || Assunto.Contains(filtro, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Todas as branches locais de um projeto. O botão direito numa branch abre checkout, mesclar, renomear, excluir, histórico
/// e copiar; as ações são as mesmas da barra, rodando só neste projeto. A tela só liga eventos: as regras moram nas ações.
/// </summary>
public partial class JanelaDeBranches : JanelaBase, IJanelaComParametro
{
    public const string Id = "projeto.branches.janela";

    readonly LeitorDeBranches _leitor;
    readonly AcoesDoProjeto _doProjeto;
    readonly AcoesDeBranch _branch;
    readonly AcoesGit _acoes;
    readonly GitAvancado _avancado;
    // A janela é reaproveitada para outro projeto: a lista de um projeto que chega depois da troca não pode aparecer no outro.
    readonly LeituraDePrevia _leitura = new();
    Projeto? _projeto;
    IReadOnlyList<LinhaDeBranch> _todas = [];

    public JanelaDeBranches(ContextoDeJanela contexto, LeitorDeBranches leitor, AcoesDoProjeto doProjeto, AcoesDeBranch branch, AcoesGit acoes,
        GitAvancado avancado) : base(contexto)
    {
        (_leitor, _doProjeto, _branch, _acoes, _avancado) = (leitor, doProjeto, branch, acoes, avancado);
        InitializeComponent();
        Loaded += async (_, _) => await RecarregarAsync();
        Closed += (_, _) => _leitura.Cancelar();
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key != Key.F5) return;
            e.Handled = true;
            await RecarregarAsync();
        };
    }

    public IReadOnlyList<LinhaDeBranch> Linhas => _todas;

    public void Receber(object? parametro)
    {
        if (parametro is not Projeto projeto) return;
        if (_projeto is { } anterior && anterior.Caminho != projeto.Caminho)
        {
            _todas = [];
            Grade.ItemsSource = null;
            Status.Text = Textos.Ler("Carregando");
        }
        _projeto = projeto;
        Title = Textos.Formatar("BranchesTitulo", projeto.Nome);
        if (IsLoaded) RecarregarAsync().SemEsperar();
    }

    public Task RecarregarAsync() => _leitura.LerAsync(RecarregarAsync);

    async Task RecarregarAsync(CancellationToken cancelar)
    {
        if (_projeto is not { } projeto) return;
        var lidas = await _leitor.ListarAsync(projeto.Caminho, cancelar);
        if (cancelar.IsCancellationRequested || !ReferenceEquals(projeto, _projeto)) return;
        if (!lidas.EhOk)
        {
            Status.Text = lidas.Erro.ToString();
            return;
        }

        var worktrees = await _avancado.WorktreesAsync(projeto.Caminho, cancelar);
        if (cancelar.IsCancellationRequested || !ReferenceEquals(projeto, _projeto)) return;
        var abertas = worktrees.EhOk
            ? worktrees.Valor.Where(w => w.Branch.Length > 0 && !GitAvancado.MesmaPasta(w.Caminho, projeto.Caminho)).ToDictionary(w => w.Branch)
            : [];
        _todas = [.. lidas.Valor.Select(b => new LinhaDeBranch(b, abertas.GetValueOrDefault(b.Nome)))];
        Filtrar();
    }

    void AoComparar(object sender, RoutedEventArgs e)
    {
        if (_projeto is { } projeto) _doProjeto.CompararBranches(projeto, (Grade.SelectedItem as LinhaDeBranch)?.Nome);
    }

    void Filtrar()
    {
        var filtro = Busca.Text.Trim();
        var visiveis = _todas.Where(l => l.Corresponde(filtro)).ToList();
        Grade.ItemsSource = visiveis;
        var atual = _todas.FirstOrDefault(l => l.Atual)?.Nome ?? "detached HEAD";
        Status.Text = Textos.Formatar("BranchesStatus", Plural.De(_todas.Count, "BranchesLocais"), atual);
    }

    void AoFiltrar(object sender, TextChangedEventArgs e) => Filtrar();

    async void AoAtualizar(object sender, RoutedEventArgs e) => await RecarregarAsync();

    async void AoNova(object sender, RoutedEventArgs e) => await RodarAsync(() => _branch.CriarAsync());

    // Duplo clique faz checkout: é a ação mais comum na lista (pede confirmação só se o checkout pedir).
    async void AoDuploClique(object sender, MouseButtonEventArgs e)
    {
        if (Grade.SelectedItem is LinhaDeBranch { Atual: false } linha) await RodarAsync(() => _acoes.CheckoutParaAsync(linha.Nome));
    }

    void AoCliqueDireito(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(Grade, origem) is DataGridRow linha) linha.IsSelected = true;
    }

    void AoAbrirMenu(object sender, ContextMenuEventArgs e)
    {
        if (Grade.SelectedItem is not LinhaDeBranch linha || _projeto is not { } projeto)
        {
            e.Handled = true;
            return;
        }

        Grade.ContextMenu = CriarMenu(linha, projeto);
    }

    internal System.Windows.Controls.ContextMenu CriarMenu(LinhaDeBranch linha, Projeto projeto)
    {
        var nome = linha.Nome;
        var ehAtual = linha.Atual ? Textos.Ler("BranchesEhAtual") : null;
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Items.Add(Item(Textos.Ler("BranchesCheckout"), "ArrowSwap", () => RodarAsync(() => _acoes.CheckoutParaAsync(nome)), ehAtual));
        menu.Items.Add(Item(Textos.Ler("BranchesCompararAtual"), "ArrowSwap", () => Sincrono(() => _doProjeto.CompararBranches(projeto, nome))));
        menu.Items.Add(Item(Textos.Ler("BranchesMesclar"), "Merge", () => RodarAsync(() => _branch.MergeAsync(nome)), ehAtual));
        menu.Items.Add(Item(Textos.Ler("BranchesRenomear"), "Rename", () => RodarAsync(() => _branch.RenomearAsync(nome))));
        menu.Items.Add(Item(Textos.Ler("BranchesExcluir"), "Delete", () => RodarAsync(() => _branch.ExcluirAsync([nome])),
            linha.Atual ? Textos.Ler("BranchesEhAtualExcluir") : null));
        menu.Items.Add(new Separator());
        var worktrees = _doProjeto.Worktrees;
        if (linha.Worktree is { } aberta)
        {
            menu.Items.Add(Item(Textos.Ler("WorktreeIrPara"), "FolderLink", () => Sincrono(() => worktrees.IrPara(aberta.Caminho))));
            menu.Items.Add(Item(Textos.Ler("WorktreeRemoverEBranch"), "Delete", async () =>
            {
                if (await worktrees.RemoverAsync(projeto, aberta.Caminho)) await RecarregarAsync();
            }, aberta.Bloqueada ? GitStation.Core.Localizacao.Mensagens.Ler("WorktreeBloqueadaNaoRemove") : null));
        }
        else
        {
            menu.Items.Add(Item(Textos.Ler("WorktreeNovaDestaBranch"), "FolderAdd", async () =>
            {
                if (await worktrees.NovaAsync(new Worktrees.PedidoDaNovaWorktree(projeto, ModoDaWorktree.BranchExistente, nome)) is not null) await RecarregarAsync();
            }, linha.Atual ? Textos.Ler("WorktreeBranchAtualDica") : null));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Textos.Ler("BranchesHistorico"), "History", () => Sincrono(() => _doProjeto.AbrirHistorico(projeto))));
        menu.Items.Add(Item(Textos.Ler("BranchesCopiarNome"), "Copy", () => Sincrono(() => _doProjeto.CopiarTexto(nome, Textos.Formatar("BranchesCopiado", nome)))));
        return menu;
    }

    async Task RodarAsync(Func<Task> acao)
    {
        if (_projeto is not { } projeto) return;
        await _doProjeto.SoNesteAsync(projeto, acao);
        await RecarregarAsync();
    }

    static Task Sincrono(Action acao)
    {
        acao();
        return Task.CompletedTask;
    }

    static Wpf.Ui.Controls.MenuItem Item(string texto, string icone, Func<Task> acao, string? motivoSeApagado = null)
    {
        var item = new Wpf.Ui.Controls.MenuItem
        {
            Header = texto,
            Icon = new SymbolIcon(FabricaDeComandos.Icone(icone)),
            IsEnabled = motivoSeApagado is null,
            ToolTip = motivoSeApagado,
            Command = new AsyncRelayCommand(acao),
        };
        ToolTipService.SetShowOnDisabled(item, true);
        return item;
    }
}
