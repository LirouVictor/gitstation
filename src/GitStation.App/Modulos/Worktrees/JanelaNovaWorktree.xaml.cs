using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Configuracoes;
using GitStation.Core.Operacoes;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Worktrees;

/// <param name="Livre">Falso se a branch já está aberta em outra pasta (o git não deixa abrir duas vezes).</param>
public sealed record OpcaoDeBranch(string Nome, string Nota, bool Livre);

public sealed class ArquivoIgnorado(string caminho, bool marcado)
{
    public string Caminho { get; } = caminho;

    public bool Marcado { get; set; } = marcado;
}

/// <summary>
/// Nova worktree: nova branch, branch existente (remota cria a local rastreando) ou commit/tag. A pasta segue o padrão de
/// Configurações até o usuário digitar outra; cada mudança replaneja no Core e mostra o erro ou o comando que vai rodar.
/// </summary>
public partial class JanelaNovaWorktree : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "git.worktree-nova";
    readonly CriacaoDeWorktree _criacao;
    readonly GitAvancado _avancado;
    readonly SugestoesDeBranches _sugestoes;
    readonly PreferenciasDeWorktrees _preferencias;
    readonly ServicoDeConfiguracoes _configuracoes;
    readonly DispatcherTimer _espera = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly EditorDeCodigo _editor;
    List<OpcaoDeBranch> _branches = [];
    PedidoDaNovaWorktree? _pedido;
    PlanoDeWorktree? _plano;
    bool _pastaManual;
    bool _sugerindo;
    int _validacao;

    public JanelaNovaWorktree(ContextoDeJanela contexto, CriacaoDeWorktree criacao, GitAvancado avancado, SugestoesDeBranches sugestoes,
        PreferenciasDeWorktrees preferencias, ServicoDeConfiguracoes configuracoes, EditorDeCodigo editor) : base(contexto)
    {
        (_criacao, _avancado, _sugestoes, _preferencias, _configuracoes, _editor) = (criacao, avancado, sugestoes, preferencias, configuracoes, editor);
        InitializeComponent();
        _espera.Tick += (_, _) =>
        {
            _espera.Stop();
            ValidarAsync().SemEsperar();
        };
        foreach (var campo in new[] { Base, Revisao })
            DependencyPropertyDescriptor.FromProperty(CampoComSugestoes.TextProperty, typeof(CampoComSugestoes)).AddValueChanged(campo, (_, _) => AoMudar(campo, new RoutedEventArgs()));
        ContentRendered += (_, _) => NomeNova.Focus();
        Closed += (_, _) => _espera.Stop();
    }

    public object? Resultado { get; private set; }

    ModoDaWorktree Modo => ModoExistente.IsChecked == true ? ModoDaWorktree.BranchExistente
        : ModoRevisao.IsChecked == true ? ModoDaWorktree.Revisao : ModoDaWorktree.NovaBranch;

    string Alvo => Modo switch
    {
        ModoDaWorktree.BranchExistente => (Branches.SelectedItem as OpcaoDeBranch)?.Nome ?? "",
        ModoDaWorktree.Revisao => Revisao.Text.Trim(),
        _ => NomeNova.Text.Trim(),
    };

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDaNovaWorktree pedido) return;
        _pedido = pedido;
        Title = Textos.Formatar("WorktreeNovaTitulo", pedido.Principal.Nome);
        DepoisNada.Content = Textos.Formatar("WorktreeDepoisNada", pedido.Principal.Nome);
        DepoisEditor.IsEnabled = _editor.Existe;
        DepoisEditor.Content = Textos.Formatar("WorktreeDepoisEditor", _editor.Nome);
        var depois = _preferencias.DepoisDeCriar;
        (depois == DepoisDeCriarWorktree.Editor && _editor.Existe ? DepoisEditor
            : depois == DepoisDeCriarWorktree.Nada ? DepoisNada : DepoisPasta).IsChecked = true;
        EscolherModo(pedido.Modo);
        CarregarAsync(pedido).SemEsperar();
    }

    async Task CarregarAsync(PedidoDaNovaWorktree pedido)
    {
        var repo = pedido.Principal.Caminho;
        var worktrees = await _avancado.WorktreesAsync(repo);
        var abertas = worktrees.EhOk ? BranchesAbertas.PorBranch(worktrees.Valor) : new Dictionary<string, WorktreeGit>();
        var locais = await _sugestoes.LocaisAsync([pedido.Principal]);
        var bases = await _sugestoes.BasesAsync([pedido.Principal]);
        var remotas = bases.Where(b => b.StartsWith("origin/", StringComparison.Ordinal) && !locais.Contains(b[7..])).ToList();
        _branches =
        [
            .. locais.Select(b => abertas.TryGetValue(b, out var w)
                ? new OpcaoDeBranch(b, Textos.Formatar("WorktreeBranchAbertaEm", BranchesAbertas.NomeDaPasta(w)), false)
                : new OpcaoDeBranch(b, "", true)),
            .. remotas.Select(r => new OpcaoDeBranch(r, Textos.Formatar("WorktreeRemotaCriaLocal", r[7..]), true)),
        ];
        Base.ItemsSource = bases;
        Revisao.ItemsSource = await _sugestoes.RevisoesAsync([pedido.Principal]);
        var atual = worktrees.EhOk ? worktrees.Valor.FirstOrDefault(w => w.Principal)?.Branch ?? "" : "";
        Base.Text = pedido.Base.Length > 0 ? pedido.Base : atual;
        if (pedido.Modo == ModoDaWorktree.NovaBranch) NomeNova.Text = pedido.Branch;
        if (pedido.Modo == ModoDaWorktree.Revisao) Revisao.Text = pedido.Branch;
        Filtrar();
        if (pedido.Modo == ModoDaWorktree.BranchExistente)
            Branches.SelectedItem = _branches.FirstOrDefault(b => b.Livre && (b.Nome == pedido.Branch || b.Nome == "origin/" + pedido.Branch));

        var ignorados = await _criacao.IgnoradosAsync(repo);
        var lembrados = _preferencias.Copiar(repo);
        Ignorados.ItemsSource = ignorados.Select(c => new ArquivoIgnorado(c,
            lembrados?.Contains(c, StringComparer.OrdinalIgnoreCase) ?? PreferenciasDeWorktrees.SugerirPorPadrao(c))).ToList();
        Ignorados.Visibility = ignorados.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        ExplicacaoDosIgnorados.Text = Textos.Ler(ignorados.Count == 0 ? "WorktreeSemIgnorados" : "WorktreeCopiarIgnoradosDica");
        Agendar();
    }

    void AoModo(object sender, RoutedEventArgs e) =>
        EscolherModo(sender == ModoExistente ? ModoDaWorktree.BranchExistente : sender == ModoRevisao ? ModoDaWorktree.Revisao : ModoDaWorktree.NovaBranch);

    void EscolherModo(ModoDaWorktree modo)
    {
        ModoNova.IsChecked = modo == ModoDaWorktree.NovaBranch;
        ModoExistente.IsChecked = modo == ModoDaWorktree.BranchExistente;
        ModoRevisao.IsChecked = modo == ModoDaWorktree.Revisao;
        PainelNova.Visibility = modo == ModoDaWorktree.NovaBranch ? Visibility.Visible : Visibility.Collapsed;
        PainelExistente.Visibility = modo == ModoDaWorktree.BranchExistente ? Visibility.Visible : Visibility.Collapsed;
        PainelRevisao.Visibility = modo == ModoDaWorktree.Revisao ? Visibility.Visible : Visibility.Collapsed;
        Agendar();
    }

    void AoFiltrar(object sender, TextChangedEventArgs e) => Filtrar();

    void Filtrar()
    {
        var selecionada = Branches.SelectedItem;
        var termo = Filtro.Text.Trim();
        Branches.ItemsSource = termo.Length == 0 ? _branches : _branches.Where(b => b.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase)).ToList();
        Branches.SelectedItem = selecionada;
    }

    void AoMudar(object sender, RoutedEventArgs e) => Agendar();

    void AoEditarPasta(object sender, TextChangedEventArgs e)
    {
        if (!_sugerindo) _pastaManual = Pasta.Text.Trim().Length > 0;
        Agendar();
    }

    void AoEscolherPasta(object sender, RoutedEventArgs e)
    {
        var dialogo = new OpenFolderDialog { Title = Textos.Ler("WorktreeEscolherPastaMae") };
        if (Path.GetDirectoryName(Pasta.Text.Trim()) is { Length: > 0 } mae && Directory.Exists(mae)) dialogo.InitialDirectory = mae;
        if (dialogo.ShowDialog(this) != true) return;
        Pasta.Text = Path.Combine(dialogo.FolderName, CriacaoDeWorktree.NomeDaPasta(Alvo.Length > 0 ? Alvo : "worktree"));
    }

    void Agendar()
    {
        if (_pedido is null) return;
        SugerirPasta();
        _plano = null;
        Criar.IsEnabled = false;
        _espera.Stop();
        _espera.Start();
    }

    void SugerirPasta()
    {
        if (_pastaManual || _pedido is null) return;
        _sugerindo = true;
        Pasta.Text = Alvo.Length == 0 ? "" : CriacaoDeWorktree.SugerirPasta(_configuracoes.Atual.Git.PastaDasWorktrees, _pedido.Principal.Caminho, Alvo);
        _sugerindo = false;
    }

    async Task ValidarAsync()
    {
        if (_pedido is null) return;
        var numero = ++_validacao;
        var pedido = new PedidoDeWorktree(_pedido.Principal.Caminho, Modo, Alvo, Base.Text.Trim(), Pasta.Text.Trim()) { Copiar = Copiar() };
        var plano = await _criacao.PlanejarAsync(pedido);
        if (numero != _validacao) return;
        _plano = plano.EhOk ? plano.Valor : null;
        Criar.IsEnabled = _plano is not null;
        Comando.Text = _plano?.Comando.ToString() ?? "";
        Comando.ToolTip = Comando.Text;
        IconeDaValidacao.Symbol = _plano is null ? SymbolRegular.ErrorCircle16 : SymbolRegular.CheckmarkCircle16;
        IconeDaValidacao.SetResourceReference(ForegroundProperty, _plano is null ? "Tema.Vermelho" : "Tema.Verde");
        Validacao.Text = _plano is not null ? Textos.Formatar("WorktreePastaLivre", Path.GetFileName(Path.GetDirectoryName(_plano.Pasta) ?? ""))
            : plano.Erro.Explicacao is { Length: > 0 } ? $"{plano.Erro.Causa} {plano.Erro.Explicacao}" : plano.Erro.Causa;
        IconeDaValidacao.Visibility = Alvo.Length == 0 && _plano is null ? Visibility.Collapsed : Visibility.Visible;
        if (Alvo.Length == 0 && _plano is null) Validacao.Text = Textos.Ler(Modo == ModoDaWorktree.BranchExistente ? "WorktreeEscolhaUmaBranch" : "WorktreeInformeOAlvo");
    }

    IReadOnlyList<string> Copiar() =>
        [.. (Ignorados.ItemsSource as IEnumerable<ArquivoIgnorado> ?? []).Where(a => a.Marcado).Select(a => a.Caminho)];

    void AoCriar(object sender, RoutedEventArgs e)
    {
        if (_plano is null) return;
        // A lista de cópia pode ter mudado depois da última validação (marcar não replaneja): vai a atual.
        var plano = _plano with { Pedido = _plano.Pedido with { Copiar = Copiar() } };
        var depois = DepoisEditor.IsChecked == true ? DepoisDeCriarWorktree.Editor
            : DepoisPasta.IsChecked == true ? DepoisDeCriarWorktree.Pasta : DepoisDeCriarWorktree.Nada;
        Resultado = new RespostaDaNovaWorktree(plano, depois);
        Close();
    }
}
