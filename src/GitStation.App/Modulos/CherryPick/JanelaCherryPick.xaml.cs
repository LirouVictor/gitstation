using System.Windows;
using GitStation.App.Modulos.OperacoesLote;
using System.Windows.Controls;
using DataGrid = System.Windows.Controls.DataGrid;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.CherryPick;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using Wpf.Ui.Controls;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Histórico dos projetos marcados. Só liga controles ao ViewModel: nenhuma regra de negócio mora aqui.</summary>
public partial class JanelaCherryPick : JanelaBase, IJanelaComParametro
{
    readonly JanelaCherryPickViewModel _modelo;
    readonly AcoesDeReset _reset;
    readonly JanelaDiff.Fabrica _diff;
    readonly ServicoDiff _servicoDiff;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly AcoesGitAvancadas _avancadas;
    readonly Worktrees.AcoesDeWorktrees _worktrees;
    bool _soConsulta;
    bool _combinando;

    public JanelaCherryPick(ContextoDeJanela contexto, JanelaCherryPickViewModel modelo, AcoesDeReset reset, JanelaDiff.Fabrica diff,
        GitStation.Core.Interacao.IServicoDeJanelas janelas, ServicoDiff servicoDiff, PreferenciasDaJanelaServico preferencias,
        AcoesGitAvancadas avancadas, Worktrees.AcoesDeWorktrees worktrees) : base(contexto)
    {
        _worktrees = worktrees;
        _modelo = modelo;
        _reset = reset;
        _diff = diff;
        _servicoDiff = servicoDiff;
        _preferencias = preferencias;
        _avancadas = avancadas;
        _janelas = janelas;
        DataContext = modelo;
        InitializeComponent();
        _modelo.Aviso += (titulo, texto, situacao) => Dispatcher.InvokeAsync(() =>
        {
            if (IsVisible)
                Avisar(titulo, texto, situacao == Situacao.Erro ? ControlAppearance.Danger
                    : situacao == Situacao.Aviso ? ControlAppearance.Caution : ControlAppearance.Success);
        });
        _modelo.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JanelaCherryPickViewModel.AbasVisiveis)) Abas.Visibility = _modelo.AbasVisiveis ? Visibility.Visible : Visibility.Collapsed;
            if (e.PropertyName is nameof(JanelaCherryPickViewModel.LadoALado) or nameof(JanelaCherryPickViewModel.Paineis))
                AjustarLarguraDosPaineis();
            if (e.PropertyName is nameof(JanelaCherryPickViewModel.LadoALado) or nameof(JanelaCherryPickViewModel.PainelAtual)) MontarPaineis();
            if (e.PropertyName is nameof(JanelaCherryPickViewModel.Escopo) or "") MarcarEscopo();
        };
        MarcarEscopo();
        MontarPaineis();
        InputBindings.Add(new KeyBinding(new CommunityToolkit.Mvvm.Input.RelayCommand(() => CampoBusca.Focus()), Key.F, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommunityToolkit.Mvvm.Input.RelayCommand(AoAlternarLayoutComando), Key.L, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommunityToolkit.Mvvm.Input.RelayCommand(() => _ = AoCherryPickComando()), Key.Enter, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommunityToolkit.Mvvm.Input.RelayCommand(() => _modelo.CarregarAsync().SemEsperar()), Key.F5, ModifierKeys.None));
        Loaded += (_, _) =>
        {
            _modelo.CarregarAsync().SemEsperar();
            MontarPaineis();
        };
        Closed += (_, _) => _modelo.Dispose();
    }

    public JanelaCherryPickViewModel Modelo => _modelo;

    void AoRedimensionarPaineis(object sender, SizeChangedEventArgs e) => AjustarLarguraDosPaineis();

    void AjustarLarguraDosPaineis()
    {
        var ladoALado = _modelo.LadoALado && _modelo.Paineis.Count > 1;
        AreaDosPaineis.HorizontalScrollBarVisibility = ladoALado ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Paineis.Width = ladoALado ? Math.Max(AreaDosPaineis.ActualWidth, _modelo.Paineis.Count * 560) : double.NaN;
    }

    readonly GitStation.Core.Interacao.IServicoDeJanelas _janelas;

    void AoExplorarCommit(object sender, RoutedEventArgs e)
    {
        if (!_soConsulta) return;
        if (sender is FrameworkElement { DataContext: PainelDeHistorico { Selecionada: { } linha } painel })
            _janelas.Abrir(JanelaExploradorGit.Id, new PedidoExploradorGit(painel.Projeto, linha.Commit.Hash));
    }

    async void AoRebaseDoCommit(object sender, RoutedEventArgs e)
    {
        if (_soConsulta && sender is FrameworkElement { DataContext: PainelDeHistorico { Selecionada: { } linha } painel })
            await _avancadas.RebaseAsync(painel.Projeto, linha.Commit.Hash, _modelo.CarregarAsync);
    }

    async void AoCombinarCommits(object sender, RoutedEventArgs e)
    {
        if (!_soConsulta || _combinando || sender is not FrameworkElement { DataContext: PainelDeHistorico painel, Tag: DataGrid grade }) return;
        var hashes = grade.SelectedItems.OfType<LinhaDeCommit>().OrderBy(l => l.Indice).Select(l => l.Commit.Hash).ToArray();
        if (hashes.Length < 2) return;
        _combinando = true;
        try { await _avancadas.CombinarAsync(painel.Projeto, hashes, _modelo.CarregarAsync); }
        finally { _combinando = false; }
    }

    void AoBuscarAlteracoes(object sender, RoutedEventArgs e)
    {
        if (_soConsulta) _janelas.Abrir(JanelaBuscaDeAlteracoes.Id, _modelo.Paineis.Select(p => p.Projeto).ToArray());
    }

    public void Receber(object? parametro)
    {
        var projetos = parametro switch
        {
            Projeto projeto => new[] { projeto },
            IReadOnlyList<Projeto> marcados => marcados,
            _ => Array.Empty<Projeto>(),
        };
        if (projetos.Count == 0) return;

        _soConsulta = true;
        Title = projetos.Count == 1 ? Localizacao.Textos.Formatar("HistoricoCommitsDoProjeto", projetos[0].Nome) : Localizacao.Textos.Ler("ComandoHistoricoDosProjetosMarcados");
        AcoesCherryPick.Visibility = Visibility.Collapsed;
        BarraDeBuscaNoHistorico.Visibility = Visibility.Visible;
        BotaoLayout.Visibility = projetos.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _modelo.ConsultarProjetos(projetos);
        if (IsLoaded) _modelo.CarregarAsync().SemEsperar();
    }

    void AoCarregarGradeDeCommits(object sender, RoutedEventArgs e)
    {
        if (sender is not GradePadrao grade) return;
        if (_soConsulta) grade.Columns[0].Visibility = Visibility.Collapsed;
        if (grade.LayoutDasColunas is not null) return;
        grade.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(AoRolarHistorico));
        // Antes do layout salvo: o padrão de "Restaurar colunas" já sai com a largura que cabe a data no idioma da tela.
        if (grade.Columns.FirstOrDefault(c => PreferenciasDeColunas.GetId(c) == "data") is { } data) LarguraDeData.Ajustar(grade, data, "g");
        grade.LayoutDasColunas = new(grade, _preferencias, GradeComLayout.Commits, fixas: 1);
        grade.LayoutDasColunas.AdicionarMenuAoCabecalho(id => id switch
        {
            "branches" => ColunasDoHistorico.Visiveis(grade.ActualWidth).Branches,
            "referencias" => ColunasDoHistorico.Visiveis(grade.ActualWidth).Referencias,
            _ => true,
        });
    }

    void AoRedimensionarGradeDeCommits(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && sender is GradePadrao grade) grade.LayoutDasColunas?.AtualizarVisibilidade();
    }

    async void AoRolarHistorico(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange <= 0 || e.ExtentHeight - e.VerticalOffset - e.ViewportHeight > e.ViewportHeight
            || sender is not DataGrid { DataContext: PainelDeHistorico painel } || e.OriginalSource is not ScrollViewer rolagem)
            return;
        var anterior = painel.Visao;
        await _modelo.CarregarMaisAsync(painel);
        if (painel.Visao is null || ReferenceEquals(anterior, painel.Visao) || !rolagem.IsLoaded) return;
        if (rolagem.VerticalOffset == 0 && e.VerticalOffset > 0) rolagem.ScrollToVerticalOffset(e.VerticalOffset);
    }

    void AoEscopoAtual(object sender, RoutedEventArgs e) => DefinirEscopo("HEAD");

    void AoEscopoTodas(object sender, RoutedEventArgs e) => DefinirEscopo("");

    void DefinirEscopo(string valor)
    {
        _modelo.Escopo = valor;
        FiltroDeBranch.GetBindingExpression(CampoComSugestoes.TextProperty)?.UpdateTarget();
        MarcarEscopo();
    }

    // Branch atual = "HEAD", Todas = vazio; uma branch digitada desmarca os dois.
    void MarcarEscopo()
    {
        EscopoAtual.IsChecked = _modelo.Escopo == "HEAD";
        EscopoTodas.IsChecked = string.IsNullOrEmpty(_modelo.Escopo);
    }

    void AoFiltrarBranch(object sender, RoutedEventArgs e) =>
        FiltroDeBranch.GetBindingExpression(CampoComSugestoes.TextProperty)?.UpdateSource();

    void AoLimparFiltros(object sender, RoutedEventArgs e) => _modelo.LimparFiltros();

    void AoAlternarLayout(object sender, RoutedEventArgs e) => AoAlternarLayoutComando();

    void AoAlternarLayoutComando() => _modelo.AlternarLayout();

    void AoAbrirFila(object sender, RoutedEventArgs e) => _modelo.AbrirFila();

    async void AoAdicionarFila(object sender, RoutedEventArgs e) => await _modelo.AdicionarAFilaAsync();

    async void AoStash(object sender, RoutedEventArgs e) => await _modelo.GuardarEmStashAsync();

    async void AoCherryPick(object sender, RoutedEventArgs e) => await AoCherryPickComando();

    Task AoCherryPickComando() => !_soConsulta && _modelo.PodeAgir ? _modelo.AplicarAgoraAsync() : Task.CompletedTask;

    void AoDiffDoCommit(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PainelDeHistorico { Selecionada: { } linha } painel }) return;
        AbrirDiff(new(painel.Projeto.Caminho, Revisoes: new(linha.Commit.Hash)));
    }

    void AoDiffDoArquivo(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { DataContext: ArquivoDoCommit arquivo, Tag: PainelDeHistorico painel })
            AbrirArquivoDoCommit(painel, arquivo);
    }

    void AoTeclaNoArquivo(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not DataGrid { DataContext: PainelDeHistorico painel, SelectedItem: ArquivoDoCommit arquivo }) return;
        AbrirArquivoDoCommit(painel, arquivo);
        e.Handled = true;
    }

    void AoDuploCliqueArquivo(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid { DataContext: PainelDeHistorico painel } grade
            || e.OriginalSource is not DependencyObject origem
            || System.Windows.Controls.ItemsControl.ContainerFromElement(grade, origem) is not DataGridRow { Item: ArquivoDoCommit arquivo }) return;
        AbrirArquivoDoCommit(painel, arquivo);
        e.Handled = true;
    }

    void AbrirArquivoDoCommit(PainelDeHistorico painel, ArquivoDoCommit arquivo)
    {
        if (painel.Selecionada is { } linha && painel.ArquivosDoCommit.Contains(arquivo))
            AbrirDiff(new(painel.Projeto.Caminho, arquivo.Caminho, new(linha.Commit.Hash)));
    }

    void AoCompararCommits(object sender, RoutedEventArgs e)
    {
        if (!_soConsulta) return;
        if (sender is not FrameworkElement { DataContext: PainelDeHistorico painel, Tag: DataGrid grade }) return;
        if (PainelDeHistorico.RevisoesParaComparar(grade.SelectedItems.OfType<LinhaDeCommit>()) is not { } revisoes)
        {
            Avisar(Textos.Ler("CherryCompararEstados"), Textos.Ler("CherrySelecioneDois"), ControlAppearance.Caution);
            return;
        }
        AbrirDiff(new(painel.Projeto.Caminho, Revisoes: revisoes));
    }

    void AoCompararIntervalo(object sender, RoutedEventArgs e)
    {
        if (_soConsulta && sender is FrameworkElement { DataContext: PainelDeHistorico { IntervaloValidado: { } revisoes } painel })
            AbrirDiff(new(painel.Projeto.Caminho, Revisoes: revisoes));
    }

    async void AoMudarSelecaoDeCommits(object sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid { DataContext: PainelDeHistorico painel } grade)
            await painel.AtualizarComparacoesAsync(_servicoDiff, grade.SelectedItems.OfType<LinhaDeCommit>().ToArray());
    }

    void AoAlteracoesLocais(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PainelDeHistorico painel)
            AbrirDiff(new(painel.Projeto.Caminho));
    }

    void AbrirDiff(AlvoDoDiff alvo) => _diff.AbrirAsync(alvo, this).SemEsperar();

    async void AoReset(object sender, RoutedEventArgs e)
    {
        if (!_soConsulta) return;
        if ((sender as FrameworkElement)?.DataContext is not PainelDeHistorico { Selecionada: { } linha } painel) return;
        await _reset.AbrirAsync(painel.Projeto, linha.Commit.Hash);
    }

    async void AoVerBranches(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PainelDeHistorico painel) await painel.VerBranchesAsync();
    }

    // Espaço marca ou desmarca todas as linhas selecionadas (Shift e Ctrl selecionam várias).
    void AoTeclaNaGrade(object sender, KeyEventArgs e)
    {
        if (_soConsulta || e.Key != Key.Space || sender is not System.Windows.Controls.DataGrid { DataContext: PainelDeHistorico painel } grade) return;
        PainelDeHistorico.Alternar(grade.SelectedItems.OfType<LinhaDeCommit>());
        e.Handled = true;
    }

    void AoDuploClique(object sender, MouseButtonEventArgs e)
    {
        if (_soConsulta || sender is not System.Windows.Controls.DataGrid { DataContext: PainelDeHistorico painel }) return;
        // Duplo clique na própria caixa: cada clique já alternou; alternar de novo desfaria o segundo.
        if (e.OriginalSource is DependencyObject origem && ProcurarAcima<System.Windows.Controls.CheckBox>(origem) is null
            && ProcurarAcima<DataGridRow>(origem)?.Item is LinhaDeCommit linha) PainelDeHistorico.Alternar([linha]);
    }

    static T? ProcurarAcima<T>(DependencyObject? filho) where T : DependencyObject
    {
        while (filho is not null and not T) filho = System.Windows.Media.VisualTreeHelper.GetParent(filho);
        return filho as T;
    }
}
