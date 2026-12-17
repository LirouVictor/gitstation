using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.Branches;

public sealed record PedidoDeComparacao(Projeto Projeto, string? Destino = null);

public partial class JanelaCompararBranches : JanelaBase, IJanelaComParametro
{
    public const string Id = "projeto.comparar-branches.janela";
    readonly LeitorDeBranches _leitor;
    readonly AcoesDoProjeto _doProjeto;
    readonly AcoesGit _acoes;
    readonly JanelaDiff.Fabrica _diff;
    readonly LeituraDePrevia _leitura = new();
    readonly LeituraDePrevia _comparar = new();
    readonly Dictionary<string, string> _referencias = new(StringComparer.Ordinal);
    PedidoDeComparacao? _pedido;
    bool _preenchendo;
    bool _inicial;

    public JanelaCompararBranches(ContextoDeJanela contexto, LeitorDeBranches leitor, AcoesDoProjeto doProjeto,
        AcoesGit acoes, JanelaDiff.Fabrica diff) : base(contexto)
    {
        (_leitor, _doProjeto, _acoes, _diff) = (leitor, doProjeto, acoes, diff);
        InitializeComponent();
        foreach (var combo in new[] { Esquerda, Direita })
            combo.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler(AoPesquisar));
        Loaded += async (_, _) => await RecarregarAsync();
        Closed += (_, _) => { _leitura.Cancelar(); _comparar.Cancelar(); };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key != Key.F5) return;
            e.Handled = true;
            await RecarregarAsync();
        };
    }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeComparacao pedido) return;
        _pedido = pedido;
        Title = $"{Textos.Ler("BranchesCompararAtual")} · {pedido.Projeto.Nome}";
        _inicial = true;
        _referencias.Clear();
        Preencher(null, null);
        if (IsLoaded) RecarregarAsync().SemEsperar();
    }

    public Task RecarregarAsync() => _leitura.LerAsync(async cancelar =>
    {
        if (_pedido is not { } pedido) return;
        Status.Text = Textos.Ler("Carregando");
        var locais = await _leitor.ListarAsync(pedido.Projeto.Caminho, cancelar);
        var remotas = await _leitor.RemotasAsync(pedido.Projeto.Caminho, cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!locais.EhOk || !remotas.EhOk)
        {
            Status.Text = (!locais.EhOk ? locais.Erro : remotas.Erro).ToString();
            return;
        }
        _referencias.Clear();
        foreach (var branch in locais.Valor.OrderBy(b => b.Nome, StringComparer.OrdinalIgnoreCase))
            _referencias.Add(branch.Nome, "refs/heads/" + branch.Nome);
        foreach (var nome in remotas.Valor)
            _referencias.Add(Textos.Formatar("BranchesRemota", nome), "refs/remotes/" + nome);
        var origem = _inicial ? locais.Valor.FirstOrDefault(b => b.Atual)?.Nome : Esquerda.SelectedItem as string;
        var destino = _inicial ? pedido.Destino : Direita.SelectedItem as string;
        _inicial = false;
        Preencher(origem, destino);
    });

    void Preencher(string? origem, string? destino)
    {
        _preenchendo = true;
        foreach (var combo in new[] { Esquerda, Direita })
        {
            combo.Items.Filter = null;
            combo.Text = "";
            combo.ItemsSource = _referencias.Keys.ToList();
            combo.SelectedItem = combo == Esquerda ? origem : destino;
        }
        _preenchendo = false;
        _comparar.LerAsync(CompararAsync).SemEsperar();
    }

    void AoPesquisar(object sender, TextChangedEventArgs e)
    {
        if (_preenchendo || sender is not ComboBox combo || e.OriginalSource is not TextBox caixa) return;
        var termo = caixa.Text;
        if (combo.SelectedItem as string == termo)
        {
            combo.Items.Filter = null;
            return;
        }
        combo.Items.Filter = string.IsNullOrEmpty(termo) ? null
            : item => item is string nome && nome.Contains(termo, StringComparison.OrdinalIgnoreCase);
        if (caixa.IsKeyboardFocused) combo.IsDropDownOpen = true;
    }

    void AoTrocarBranch(object sender, SelectionChangedEventArgs e)
    {
        if (_preenchendo) return;
        if (sender is ComboBox { SelectedItem: not null } combo) combo.Items.Filter = null;
        _comparar.LerAsync(CompararAsync).SemEsperar();
    }

    void AoInverter(object sender, RoutedEventArgs e) =>
        Preencher(Direita.SelectedItem as string, Esquerda.SelectedItem as string);

    async void AoAtualizar(object sender, RoutedEventArgs e) => await RecarregarAsync();

    async void AoBuscarRemotas(object sender, RoutedEventArgs e)
    {
        if (_pedido is not { } pedido) return;
        BuscarRemotas.IsEnabled = false;
        try
        {
            await _doProjeto.SoNesteAsync(pedido.Projeto, _acoes.FetchAsync);
            if (IsLoaded && _pedido == pedido) await RecarregarAsync();
        }
        finally { BuscarRemotas.IsEnabled = true; }
    }

    async Task CompararAsync(CancellationToken cancelar)
    {
        SoEsquerda.ItemsSource = SoDireita.ItemsSource = null;
        TotalEsquerda.Text = TotalDireita.Text = "";
        Status.Text = "";
        Inverter.IsEnabled = Esquerda.SelectedItem is not null || Direita.SelectedItem is not null;
        if (_pedido is not { } pedido || Esquerda.SelectedItem is not string x || Direita.SelectedItem is not string y) return;
        Status.Text = Textos.Ler("Carregando");
        var resultado = await _leitor.CompararAsync(pedido.Projeto.Caminho, _referencias[x], _referencias[y], cancelar);
        if (cancelar.IsCancellationRequested) return;
        if (!resultado.EhOk)
        {
            Status.Text = resultado.Erro.ToString();
            return;
        }
        SoEsquerda.ItemsSource = resultado.Valor.Esquerda;
        SoDireita.ItemsSource = resultado.Valor.Direita;
        TotalEsquerda.Text = Textos.Formatar("BranchesExclusivos", x, resultado.Valor.Esquerda.Length);
        TotalDireita.Text = Textos.Formatar("BranchesExclusivos", y, resultado.Valor.Direita.Length);
        Status.Text = Textos.Ler("BranchesVerDiff");
    }

    void AoDuploClique(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox lista && e.OriginalSource is DependencyObject origem &&
            ItemsControl.ContainerFromElement(lista, origem) is ListBoxItem { DataContext: CommitExclusivo commit })
            AbrirDiff(commit);
    }

    void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not ListBox { SelectedItem: CommitExclusivo commit }) return;
        e.Handled = true;
        AbrirDiff(commit);
    }

    void AbrirDiff(CommitExclusivo commit)
    {
        if (_pedido is { } pedido)
            _diff.AbrirAsync(new(pedido.Projeto.Caminho, Revisoes: new(commit.Hash)), this, modal: true).SemEsperar();
    }
}
