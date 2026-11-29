using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.CherryPick;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Uma linha da grade. A marcação vive no painel (por hash) para sobreviver a filtros e recargas.</summary>
public sealed partial class LinhaDeCommit(CommitLinha commit, int indice, bool marcado) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDasBranches), nameof(DicaDasBranches))]
    MapaBranches? _mapa;

    [ObservableProperty]
    bool _marcado = marcado;

    public CommitLinha Commit { get; } = commit;

    public LinhaDoGrafo? Grafo { get; set; }

    public int Indice { get; } = indice;

    public string Curto => Commit.Curto;

    public string Autor => Commit.Autor;

    public DateTime Data => Commit.Data;

    public string Assunto => Commit.Assunto;

    public string Refs => Commit.Refs;

    public string ResumoDasBranches
    {
        get
        {
            if (Mapa is null) return "—";
            var nomes = Mapa.De(Commit.Hash);
            return nomes.Count == 0 ? "Sem branch" : LeitorDeHistorico.ResumoBranches(nomes);
        }
    }

    public string DicaDasBranches => Mapa is null ? "Branches ainda não disponíveis." :
        string.Join(Environment.NewLine, Mapa.De(Commit.Hash));

    public bool EhMerge => Commit.Merge;

    internal Action<LinhaDeCommit>? AoMarcar { get; set; }

    partial void OnMarcadoChanged(bool value) => AoMarcar?.Invoke(this);
}

/// <summary>
/// O histórico de um projeto: lê o git log uma vez, monta o índice em memória e filtra sem tocar no git. A grade só vê as linhas
/// do filtro (virtualizadas pelo DataGrid).
/// </summary>
public sealed partial class PainelDeHistorico(Projeto projeto, LeitorDeHistorico leitor, LeitorDeDetalhes detalhes, bool somenteConsulta = false) : ObservableObject, IDisposable
{
    readonly HashSet<string> _marcados = [];
    List<CommitLinha> _commits = [];
    IndiceCommits? _indice;
    IReadOnlyList<LinhaDoGrafo>? _grafoCompleto;
    FiltroHistorico _filtro = new();
    CancellationTokenSource? _detalheEmCurso;
    CancellationTokenSource? _intervaloEmCurso;
    int _leitura;
    Task<GitStation.Core.Resultado<MapaBranches>>? _leituraDoMapa;
    MapaBranches? _mapa;

    [ObservableProperty]
    ICollectionView? _visao;

    [ObservableProperty]
    string _status = "Carregando…";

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

    /// <summary>Linhas selecionadas na grade (Ctrl/Shift). A comparação só vale com exatamente duas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeComparar))]
    int _quantidadeSelecionada;

    public bool PodeComparar => QuantidadeSelecionada == 2;

    const string DicaDeSelecao = "Selecione dois commits para comparar o intervalo.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCompararIntervalo))]
    RevisoesDoDiff? _intervaloValidado;

    [ObservableProperty]
    string _dicaDoIntervalo = DicaDeSelecao;

    public bool PodeCompararIntervalo => IntervaloValidado is not null;

    /// <summary>Os dois commits na ordem de comparar: o mais antigo (mais abaixo na grade) é o "antes" e o mais novo, o "depois".</summary>
    public static (LinhaDeCommit Antes, LinhaDeCommit Depois)? ParaComparar(IEnumerable<LinhaDeCommit> selecionadas)
    {
        var linhas = selecionadas.OrderBy(l => l.Indice).ToArray();
        return linhas.Length == 2 ? (linhas[1], linhas[0]) : null;
    }

    public static RevisoesDoDiff? RevisoesParaComparar(IEnumerable<LinhaDeCommit> selecionadas) =>
        ParaComparar(selecionadas) is var (antes, depois) ? new(depois.Commit.Hash, antes.Commit.Hash) : null;

    public async Task AtualizarComparacoesAsync(ServicoDiff servico, IReadOnlyList<LinhaDeCommit> selecionadas)
    {
        _intervaloEmCurso?.Cancel();
        _intervaloEmCurso = null;
        IntervaloValidado = null;
        DicaDoIntervalo = DicaDeSelecao;
        QuantidadeSelecionada = selecionadas.Count;
        if (!SomenteConsulta || RevisoesParaComparar(selecionadas) is not { } revisoes) return;

        DicaDoIntervalo = "Verificando se os commits formam um intervalo…";
        using var cancelar = new CancellationTokenSource();
        _intervaloEmCurso = cancelar;
        try
        {
            var validado = await servico.PrepararIntervaloAsync(Projeto.Caminho, revisoes, cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            IntervaloValidado = validado.EhOk ? validado.Valor : null;
            DicaDoIntervalo = validado.EhOk
                ? "Compara o estado anterior ao primeiro commit com o estado do segundo e mostra o saldo das mudanças."
                : validado.Erro.ToString();
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_intervaloEmCurso, cancelar)) _intervaloEmCurso = null;
        }
    }

    public Projeto Projeto { get; } = projeto;

    public bool SomenteConsulta { get; } = somenteConsulta;

    public int QuantidadeMarcados => _marcados.Count;

    public event Action? MarcacaoMudou;

    /// <summary>Marcados do mais antigo para o mais novo, que é a ordem de aplicar.</summary>
    public IReadOnlyList<CommitLinha> Marcados => [.. _commits.Where(c => _marcados.Contains(c.Hash)).Reverse()];

    public async Task CarregarAsync(string escopo, bool merges, bool atualizarBranches = false)
    {
        var leitura = ++_leitura;
        if (atualizarBranches || _leituraDoMapa is null)
            _leituraDoMapa = Task.Run(() => leitor.MontarMapaAsync(Projeto.Caminho));
        var mapa = _leituraDoMapa;
        Status = "Carregando…";
        var lido = await leitor.LerAsync(Projeto.Caminho, escopo, merges);
        if (leitura != _leitura) return;
        if (!lido.EhOk)
        {
            (_commits, _indice, _grafoCompleto, Status) = ([], null, null, lido.Erro.Causa);
            Visao = null;
            return;
        }

        var commits = lido.Valor.ToList();
        var indice = await Task.Run(() => new IndiceCommits(commits));
        if (leitura != _leitura) return;
        (_commits, _indice, _grafoCompleto) = (commits, indice, null);
        _marcados.IntersectWith(_commits.Select(c => c.Hash));
        Aplicar(_filtro);
        var resultado = await mapa;
        if (leitura != _leitura) return;
        _mapa = resultado.EhOk ? resultado.Valor : null;
        if (Visao is ListCollectionView vista)
            foreach (LinhaDeCommit linha in vista.SourceCollection) linha.Mapa = _mapa;
    }

    public void Filtrar(FiltroHistorico filtro)
    {
        if (filtro != _filtro) Aplicar(filtro);
    }

    public void Aplicar(FiltroHistorico filtro)
    {
        _filtro = filtro;
        if (_indice is null) return;
        var linhas = _indice.Buscar(filtro).Select(Linha).ToList();
        var grafo = linhas.Count == _commits.Count
            ? _grafoCompleto ??= GrafoDeCommits.Montar(_commits)
            : GrafoDeCommits.Montar(linhas.Select(l => l.Commit).ToArray());
        for (var i = 0; i < linhas.Count; i++) linhas[i].Grafo = grafo[i];
        var hash = Selecionada?.Commit.Hash;
        var visao = new ListCollectionView(linhas);
        if (Visao is ListCollectionView antiga) foreach (var s in antiga.SortDescriptions) visao.SortDescriptions.Add(s);
        Visao = visao;
        if (hash is not null) Selecionada = linhas.Find(l => l.Commit.Hash == hash);
        Status = linhas.Count == _commits.Count ? $"{_commits.Count} commits" : $"{linhas.Count} de {_commits.Count} commits";
    }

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
        _leitura++;
        _detalheEmCurso?.Cancel();
        _intervaloEmCurso?.Cancel();
    }

    public async Task VerBranchesAsync()
    {
        if (Selecionada is not { } linha) return;
        MostraBranches = !MostraBranches;
        if (!MostraBranches) return;
        Branches = [];
        EstadoDasBranches = "Procurando branches…";
        var resultado = await leitor.ConsultarBranchesDoCommitAsync(Projeto.Caminho, linha.Commit.Hash);
        if (Selecionada != linha || !MostraBranches) return;
        Branches = resultado.ValorOu([]);
        EstadoDasBranches = !resultado.EhOk ? resultado.Erro.ToString()
            : Branches.Count == 0 ? "Nenhuma branch contém este commit." : $"Branches que contêm o commit ({Branches.Count})";
    }

    [ObservableProperty]
    IReadOnlyList<ArquivoDoCommit> _arquivosDoCommit = [];

    partial void OnSelecionadaChanged(LinhaDeCommit? value) => _ = CarregarDetalheAsync(value);

    LinhaDeCommit Linha(int indice)
    {
        var commit = _commits[indice];
        return new LinhaDeCommit(commit, indice, _marcados.Contains(commit.Hash)) { AoMarcar = AoMarcar, Mapa = _mapa };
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
        MostraBranches = false;
        Branches = [];
        EstadoDasBranches = "";
        ArquivosDoCommit = [];
        DetalheTexto = "";
        if (linha is null) return;

        var cancelar = _detalheEmCurso = new CancellationTokenSource();
        try
        {
            var d = await detalhes.LerAsync(Projeto.Caminho, linha.Commit.Hash, cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            var cabecalho = $"{linha.Commit.Hash}\n{linha.Autor} <{linha.Commit.Email}> · {linha.Data:dd/MM/yyyy HH:mm}\n\n";
            DetalheTexto = cabecalho + d.Mensagem;
            ArquivosDoCommit = d.Arquivos;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
