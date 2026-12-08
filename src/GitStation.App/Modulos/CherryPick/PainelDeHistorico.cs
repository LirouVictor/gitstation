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
/// O histórico de um projeto. Na consulta, apresenta um recorte inicial enquanto prepara o índice completo.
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
    const int LimiteInicial = 300;
    string? _situacaoParcial;
    Task<GitStation.Core.Resultado<MapaBranches>>? _leituraDoMapa;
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

    public async Task CarregarAsync(string escopo, bool merges, bool atualizarBranches = false)
    {
        var leitura = ++_leitura;
        if (atualizarBranches || _leituraDoMapa is null)
            _leituraDoMapa = Task.Run(() => leitor.MontarMapaAsync(Projeto.Caminho));
        var mapa = _leituraDoMapa;
        Status = Textos.Ler("Carregando");
        DescricaoDoVazio = Textos.Ler("AjusteOsFiltros");
        _situacaoParcial = null;
        var lido = SomenteConsulta
            ? await leitor.LerPrimeirosAsync(Projeto.Caminho, escopo, merges, LimiteInicial + 1)
            : await leitor.LerAsync(Projeto.Caminho, escopo, merges);
        if (leitura != _leitura) return;
        if (SomenteConsulta && lido.EhOk && lido.Valor.Count > LimiteInicial)
        {
            _situacaoParcial = Textos.Ler("CarregandoRestanteHistorico");
            if (!await AplicarLeituraAsync(leitura, lido.Valor.Take(LimiteInicial).ToArray(), parcial: true)) return;
            lido = await leitor.LerAsync(Projeto.Caminho, escopo, merges);
            if (leitura != _leitura) return;
            if (!lido.EhOk)
            {
                _situacaoParcial = Textos.Formatar("HistoricoParcial", lido.Erro.Causa);
                Aplicar(_filtro);
                return;
            }
            _situacaoParcial = null;
        }
        if (leitura != _leitura) return;
        if (!lido.EhOk)
        {
            var semReferencia = !string.IsNullOrWhiteSpace(escopo) && !await leitor.ReferenciaExisteAsync(Projeto.Caminho, escopo);
            if (leitura != _leitura) return;
            (_commits, _indice, _grafoCompleto) = ([], null, null);
            Status = semReferencia ? Textos.Ler("HistoricoSemReferenciaStatus") : lido.Erro.Causa;
            if (semReferencia) DescricaoDoVazio = Textos.Formatar("HistoricoSemReferencia", escopo.Trim());
            Visao = null;
            return;
        }

        if (!await AplicarLeituraAsync(leitura, lido.Valor, parcial: false)) return;
        var resultado = await mapa;
        if (leitura != _leitura) return;
        _mapa = resultado.EhOk ? resultado.Valor : null;
        if (Visao is ListCollectionView vista)
            foreach (LinhaDeCommit linha in vista.SourceCollection) linha.Mapa = _mapa;
    }

    async Task<bool> AplicarLeituraAsync(int leitura, IReadOnlyList<CommitLinha> lidos, bool parcial)
    {
        var commits = lidos.ToList();
        var (indice, grafo) = await Task.Run(() => (new IndiceCommits(commits), GrafoDeCommits.Montar(commits)));
        if (leitura != _leitura) return false;
        (_commits, _indice, _grafoCompleto) = (commits, indice, grafo);
        if (!parcial) _marcados.IntersectWith(_commits.Select(c => c.Hash));
        Aplicar(_filtro);
        return true;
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
        var contagem = linhas.Count == _commits.Count ? Textos.Formatar("ContagemCommits", _commits.Count)
            : Textos.Formatar("ContagemCommitsFiltrados", linhas.Count, _commits.Count);
        Status = _situacaoParcial is null ? contagem : Textos.Formatar("HistoricoRecorte", contagem, _situacaoParcial);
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
        EstadoDasBranches = Textos.Ler("HistoricoProcurandoBranches");
        var resultado = _mapa is { } mapa ? GitStation.Core.Resultado.Ok(mapa.De(linha.Commit.Hash))
            : await leitor.ConsultarBranchesDoCommitAsync(Projeto.Caminho, linha.Commit.Hash);
        if (Selecionada != linha || !MostraBranches) return;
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
            var cabecalho = $"{linha.Commit.Hash}\n{linha.Autor} <{linha.Commit.Email}> · {linha.Data:g}\n\n";
            DetalheTexto = cabecalho + d.Mensagem;
            ArquivosDoCommit = d.Arquivos;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
