using GitStation.App.Localizacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.CherryPick;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// O histórico de um projeto. Na consulta, carrega mais commits conforme o usuário navega ou pesquisa.
/// </summary>
public sealed partial class PainelDeHistorico(Projeto projeto, LeitorDeHistorico leitor, LeitorDeDetalhes detalhes, bool somenteConsulta = false) : ObservableObject, IDisposable
{
    readonly HashSet<string> _marcados = [];
    Action<LinhaDeCommit>? _aoMarcar; // um delegate para todas as linhas: o grupo de método criava um por commit
    List<CommitLinha> _commits = [];
    FiltroHistorico _filtro = new();
    CancellationTokenSource? _detalheEmCurso;
    CancellationTokenSource? _intervaloEmCurso;
    int _leitura;
    const int LimiteInicial = 300;
    (string Escopo, bool Merges) _consulta;
    ContinuacaoDoHistorico? _continuacao;
    bool _temMais;
    bool _carregando;
    bool _descartado;
    CancellationTokenSource? _consultaEmCurso;
    string? _situacaoParcial;
    CancellationTokenSource? _cancelarMapa;
    Task<MapaBranches?>? _leituraDoMapa;
    MapaBranches? _mapa;

    [ObservableProperty]
    ICollectionView? _visao;

    [ObservableProperty]
    string _status = Textos.Ler("Carregando");

    /// <summary>Texto da grade vazia: diz quando o projeto não tem a branch ou tag pedida.</summary>
    [ObservableProperty]
    string _descricaoDoVazio = Textos.Ler("AjusteOsFiltros");

    [ObservableProperty]
    LinhaDeCommit? _selecionada;

    [ObservableProperty]
    string _detalheTexto = "";

    [ObservableProperty]
    string _estadoDasBranches = "";

    [ObservableProperty]
    IReadOnlyList<string> _branches = [];

    [ObservableProperty]
    bool _mostraBranches;

    [ObservableProperty]
    bool _visivel = true;

    // Etapas da tela deste painel, na ordem em que a JanelaCherryPick as liga (JanelaCherryPick.Montagem.cs).
    [ObservableProperty]
    bool _conteudoMontado;

    [ObservableProperty]
    bool _arquivosMontados;

    /// <summary>Linhas selecionadas na grade (Ctrl/Shift). A comparação só vale com exatamente duas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeComparar))]
    [NotifyPropertyChangedFor(nameof(PodeCombinar))]
    int _quantidadeSelecionada;

    public bool PodeComparar => QuantidadeSelecionada == 2;
    public bool PodeCombinar => QuantidadeSelecionada > 1;

    static string DicaDeSelecao => Textos.Ler("SelecioneDoisCommits");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCompararIntervalo))]
    RevisoesDoDiff? _intervaloValidado;

    [ObservableProperty]
    string _dicaDoIntervalo = DicaDeSelecao;

    public bool PodeCompararIntervalo => IntervaloValidado is not null;

    public Projeto Projeto { get; } = projeto;

    public bool SomenteConsulta { get; } = somenteConsulta;

    public int QuantidadeMarcados => _marcados.Count;

    /// <summary>Branches de cada commit, quando já lidas: responde "onde está" sem rodar git.</summary>
    public MapaBranches? Mapa => _mapa;

    public event Action? MarcacaoMudou;

    /// <summary>Marcados do mais antigo para o mais novo, que é a ordem de aplicar.</summary>
    public IReadOnlyList<CommitLinha> Marcados => [.. _commits.Where(c => _marcados.Contains(c.Hash)).Reverse()];

    /// <summary>Marca ou desmarca todas as linhas dadas (Espaço com várias selecionadas).</summary>
    public static void Alternar(IEnumerable<LinhaDeCommit> linhas)
    {
        var lista = linhas.ToList();
        if (lista.Count == 0) return;
        var valor = !lista[0].Marcado;
        foreach (var l in lista) l.Marcado = valor;
    }

    public void DesmarcarTudo()
    {
        _marcados.Clear();
        if (Visao is not null) foreach (LinhaDeCommit l in Visao.SourceCollection) l.Marcado = false;
        MarcacaoMudou?.Invoke();
    }

    public void Dispose()
    {
        if (_descartado) return;
        _descartado = true;
        _leitura++;
        CancelarFiltro();
        _consultaEmCurso?.Cancel();
        _detalheEmCurso?.Cancel();
        _intervaloEmCurso?.Cancel();
        InvalidarMapa();
        (_commits, _historico) = ([], null);
        _continuacao = null;
        Selecionada = null;
        Visao = null;
    }

    [ObservableProperty]
    IReadOnlyList<ArquivoDoCommit> _arquivosDoCommit = [];

    partial void OnSelecionadaChanged(LinhaDeCommit? value) => CarregarDetalheAsync(value).SemEsperar();

    LinhaDeCommit Linha(int indice)
    {
        var commit = _commits[indice];
        return new LinhaDeCommit(commit, indice, _marcados.Contains(commit.Hash))
        {
            AoMarcar = _aoMarcar ??= AoMarcar, Mapa = _mapa, AbertasEmOutraPasta = _abertas ??= AbertasEmOutraPasta(),
        };
    }

    IReadOnlyDictionary<string, string>? _abertas;

    // Lido uma vez por painel (arquivos, sem git); a pasta deste projeto fica de fora: a branch dela é a atual.
    Dictionary<string, string> AbertasEmOutraPasta()
    {
        var todas = GitStation.Core.Worktrees.DeteccaoDeWorktree.BranchesAbertas(Projeto.Repositorio);
        return todas.Where(par => !GitAvancado.MesmaPasta(par.Value, Projeto.Caminho)).ToDictionary(par => par.Key, par => par.Value);
    }

    void AoMarcar(LinhaDeCommit linha)
    {
        if (linha.Marcado) _marcados.Add(linha.Commit.Hash);
        else _marcados.Remove(linha.Commit.Hash);
        MarcacaoMudou?.Invoke();
    }

    async Task CarregarDetalheAsync(LinhaDeCommit? linha)
    {
        _detalheEmCurso?.Cancel();
        LimparBranches();
        ArquivosDoCommit = [];
        DetalheTexto = "";
        if (linha is null) return;

        var cancelar = _detalheEmCurso = new CancellationTokenSource();
        try
        {
            var d = await detalhes.LerAsync(Projeto.Caminho, linha.Commit.Hash, cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            var cabecalho = $"{linha.Commit.Hash}\n{linha.Autor} <{linha.Commit.Email}> · {linha.Data:g}\n\n";
            DetalheTexto = cabecalho + d.Mensagem;
            ArquivosDoCommit = d.Arquivos;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
