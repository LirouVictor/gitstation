using GitStation.Core.Comandos;
using GitStation.App.Localizacao;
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

    /// <summary>Branch da ponta → pasta, para as branches deste commit que estão abertas em outra worktree.</summary>
    public IReadOnlyDictionary<string, string> AbertasEmOutraPasta { get; init; } = new Dictionary<string, string>();

    IEnumerable<string> BranchesNaPonta => Commit.Refs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(r => r.StartsWith("HEAD -> ", StringComparison.Ordinal) ? r[8..] : r)
        .Where(AbertasEmOutraPasta.ContainsKey);

    public bool TemWorktree => AbertasEmOutraPasta.Count > 0 && BranchesNaPonta.Any();

    public string DicaDaWorktree => string.Join(Environment.NewLine,
        BranchesNaPonta.Select(b => Textos.Formatar("WorktreeHistoricoAbertaEm", b, AbertasEmOutraPasta[b])));

    public string ResumoDasBranches
    {
        get
        {
            if (Mapa is null) return "—";
            var nomes = Mapa.De(Commit.Hash);
            return nomes.Count == 0 ? Textos.Ler("SemBranch") : LeitorDeHistorico.ResumoBranches(nomes);
        }
    }

    public string DicaDasBranches => Mapa is null ? Textos.Ler("BranchesIndisponiveis") :
        string.Join(Environment.NewLine, Mapa.De(Commit.Hash));

    public bool EhMerge => Commit.Merge;

    internal Action<LinhaDeCommit>? AoMarcar { get; set; }

    partial void OnMarcadoChanged(bool value) => AoMarcar?.Invoke(this);
}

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

        DicaDoIntervalo = Textos.Ler("HistoricoVerificandoIntervalo");
        using var cancelar = new CancellationTokenSource();
        _intervaloEmCurso = cancelar;
        try
        {
            var validado = await servico.PrepararIntervaloAsync(Projeto.Caminho, revisoes, cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            IntervaloValidado = validado.EhOk ? validado.Valor : null;
            DicaDoIntervalo = validado.EhOk
                ? Textos.Ler("HistComparaIntervalo")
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

    /// <summary>Branches de cada commit, quando já lidas: responde "onde está" sem rodar git.</summary>
    public MapaBranches? Mapa => _mapa;

    public event Action? MarcacaoMudou;

    /// <summary>Marcados do mais antigo para o mais novo, que é a ordem de aplicar.</summary>
    public IReadOnlyList<CommitLinha> Marcados => [.. _commits.Where(c => _marcados.Contains(c.Hash)).Reverse()];

    public Task CarregarAsync(string escopo, bool merges, bool atualizarBranches = false, FiltroHistorico? filtro = null)
    {
        if (_descartado) return Task.CompletedTask;
        if (filtro is not null) _filtro = filtro;
        _consulta = (escopo, merges);
        _continuacao = null;
        _temMais = false;
        return CarregarTrechoAsync(escopo, merges, paginar: SomenteConsulta && _filtro == new FiltroHistorico(),
            atualizarBranches, expandir: false);
    }

    internal bool PodeCarregarMais => _temMais && !_carregando && !_descartado;

    internal Task CarregarMaisAsync() => PodeCarregarMais
        ? CarregarTrechoAsync(_consulta.Escopo, _consulta.Merges, paginar: true, atualizarBranches: false, expandir: true)
        : Task.CompletedTask;

    internal void CancelarLeitura(bool atualizarBranches)
    {
        if (_consultaEmCurso is not { } leitura) return;
        if (atualizarBranches && _leituraDoMapa is not null) InvalidarMapa();
        if (leitura.IsCancellationRequested) return;
        _leitura++;
        CancelarFiltro();
        leitura.Cancel();
    }

    async Task CarregarTrechoAsync(string escopo, bool merges, bool paginar, bool atualizarBranches, bool expandir)
    {
        if (_descartado) return;
        var leitura = ++_leitura;
        CancelarFiltro();
        _consultaEmCurso?.Cancel();
        using var cancelar = _consultaEmCurso = new();
        _carregando = true;
        if (atualizarBranches) InvalidarMapa();
        if (!SomenteConsulta) _leituraDoMapa ??= MontarMapaEmSegundoPlanoAsync();
        var mapa = _leituraDoMapa;
        Status = Textos.Ler(expandir ? "CarregandoMaisHistorico" : "Carregando");
        DescricaoDoVazio = Textos.Ler("AjusteOsFiltros");
        try
        {
            if (paginar)
            {
                await CarregarPaginaAsync(leitura, escopo, merges, expandir, cancelar.Token);
                return;
            }
            var lido = await Task.Run(() => leitor.LerAsync(Projeto.Caminho, escopo, merges, cancelar.Token), cancelar.Token);
            if (leitura != _leitura) return;
            if (!lido.EhOk)
            {
                await MostrarFalhaAsync(leitura, escopo, preservarParcial: false, lido.Erro.Causa, cancelar.Token);
                return;
            }
            _situacaoParcial = null;
            if (!await AplicarLeituraAsync(leitura, lido.Valor, parcial: false)) return;
            if (mapa is not null) await AplicarMapaAsync(mapa, leitura);
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested) { }
        finally
        {
            try
            {
                // Mesmo com falha ou substituição no log, o mapa ainda ocupa a vaga do painel.
                if (mapa is not null) await mapa;
            }
            finally
            {
                if (ReferenceEquals(_consultaEmCurso, cancelar))
                {
                    _consultaEmCurso = null;
                    _carregando = false;
                }
            }
        }
    }

    async Task MostrarFalhaAsync(int leitura, string escopo, bool preservarParcial, string erro, CancellationToken cancelar)
    {
        if (preservarParcial && _commits.Count > 0)
        {
            _situacaoParcial = Textos.Formatar("HistoricoParcial", erro);
            if (_historico is { } historico)
            {
                _historico = historico with { Leitura = leitura };
                await SolicitarFiltroAsync();
            }
            return;
        }
        var semReferencia = !string.IsNullOrWhiteSpace(escopo) && !await leitor.ReferenciaExisteAsync(Projeto.Caminho, escopo, cancelar);
        if (leitura != _leitura) return;
        (_commits, _historico, _temMais) = ([], null, false);
        _continuacao = null;
        Status = semReferencia ? Textos.Ler("HistoricoSemReferenciaStatus") : erro;
        if (semReferencia) DescricaoDoVazio = Textos.Formatar("HistoricoSemReferencia", escopo.Trim());
        Visao = null;
    }

    async Task<MapaBranches?> AplicarMapaAsync(Task<MapaBranches?> mapa, int leitura)
    {
        var resultado = await mapa;
        if (leitura == _leitura && ReferenceEquals(mapa, _leituraDoMapa))
        {
            _mapa = resultado;
            if (Visao is ListCollectionView vista)
                foreach (LinhaDeCommit linha in vista.SourceCollection) linha.Mapa = resultado;
        }
        return resultado;
    }

    async Task<MapaBranches?> MontarMapaEmSegundoPlanoAsync()
    {
        var cancelar = _cancelarMapa = new();
        try
        {
            var resultado = await Task.Run(() => leitor.MontarMapaAsync(Projeto.Caminho, cancelar.Token), cancelar.Token);
            return resultado.EhOk ? resultado.Valor : null;
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_cancelarMapa, cancelar))
            {
                _cancelarMapa = null;
                cancelar.Dispose();
            }
        }
    }

    void InvalidarMapa()
    {
        var (cancelar, leitura) = (_cancelarMapa, _leituraDoMapa);
        (_leituraDoMapa, _mapa, _cancelarMapa) = (null, null, null);
        if (cancelar is not null && leitura is not null) CancelarMapaAsync(cancelar, leitura).SemEsperar();
        LimparBranches();
    }

    static async Task CancelarMapaAsync(CancellationTokenSource cancelar, Task<MapaBranches?> leitura)
    {
        // O runner encerra e espera o Git no callback de cancelamento.
        using (cancelar)
            await Task.WhenAll(cancelar.CancelAsync(), leitura).ConfigureAwait(false);
    }

    async Task<bool> AplicarLeituraAsync(int leitura, IReadOnlyList<CommitLinha> lidos, bool parcial)
    {
        var commits = lidos.ToList();
        var (indice, grafo) = await Task.Run(() => (new IndiceCommits(commits), GrafoDeCommits.Montar(commits)));
        if (leitura != _leitura) return false;
        _historico = new(leitura, commits, indice, grafo, parcial);
        await SolicitarFiltroAsync();
        return leitura == _leitura;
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

    public async Task VerBranchesAsync()
    {
        if (_descartado || Selecionada is not { } linha) return;
        MostraBranches = !MostraBranches;
        if (!MostraBranches) return;
        Branches = [];
        EstadoDasBranches = Textos.Ler("HistoricoProcurandoBranches");
        var leituraDoMapa = _leituraDoMapa;
        var mapa = _mapa;
        if (mapa is null)
        {
            leituraDoMapa = _leituraDoMapa ??= MontarMapaEmSegundoPlanoAsync();
            mapa = await AplicarMapaAsync(leituraDoMapa, _leitura);
            if (!ReferenceEquals(leituraDoMapa, _leituraDoMapa) || Selecionada != linha || !MostraBranches) return;
        }
        var resultado = mapa is not null ? GitStation.Core.Resultado.Ok(mapa.De(linha.Commit.Hash))
            : await leitor.ConsultarBranchesDoCommitAsync(Projeto.Caminho, linha.Commit.Hash);
        if (!ReferenceEquals(leituraDoMapa, _leituraDoMapa) || Selecionada != linha || !MostraBranches) return;
        Branches = resultado.ValorOu([]);
        EstadoDasBranches = !resultado.EhOk ? resultado.Erro.ToString()
            : Branches.Count == 0 ? Textos.Ler("HistNenhumaBranch") : Textos.Formatar("HistBranchesQueContem", Branches.Count);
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

    void LimparBranches()
    {
        MostraBranches = false;
        Branches = [];
        EstadoDasBranches = "";
    }
}
