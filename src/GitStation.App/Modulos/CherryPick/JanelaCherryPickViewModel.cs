using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.OperacoesLote;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>
/// Janela Cherry-pick: os projetos marcados, cada um com seu histórico, sob os mesmos filtros. As ações trabalham sobre os commits
/// marcados em todos os painéis: aplicar na hora, guardar em stash ou entrar na fila.
/// </summary>
public sealed partial class JanelaCherryPickViewModel : ObservableObject, IDisposable
{
    public const string IdDaFila = "cherry.fila";

    readonly LeitorDeHistorico _leitor;
    readonly PreparadorDeCherryPick _preparador;
    readonly CherryPickEmLote _cherry;
    readonly StashDeCommitsEmLote _stash;
    readonly ServicoDaFila _fila;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly AcoesDeReset _reset;
    readonly IServicoDeJanelas _janelas;
    readonly SugestoesDeBranches _sugestoes;
    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(220) };
    readonly Dictionary<PainelDeHistorico, FiltrosDaAba> _filtros = [];
    readonly Dictionary<PainelDeHistorico, (string Escopo, bool Merges, bool Completo)> _leituras = [];
    bool _consulta;
    bool _carregou;
    bool _restaurando;

    internal sealed record FiltrosDaAba(FiltroHistorico Filtro, string Escopo = "HEAD", bool Merges = true);

    [ObservableProperty]
    string _texto = "";

    [ObservableProperty]
    bool _pesquisarEmTodosProjetos;

    [ObservableProperty]
    string _autor = "";

    [ObservableProperty]
    DateTime? _de;

    [ObservableProperty]
    DateTime? _ate;

    // Cherry-pick procura commits em todas as branches e sem merges; a consulta troca para HEAD com merges em ConsultarProjetos.
    [ObservableProperty]
    string _escopo = "";

    [ObservableProperty]
    bool _mostrarMerges;

    [ObservableProperty]
    bool _ladoALado = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AbasVisiveis))]
    PainelDeHistorico? _painelAtual;

    [ObservableProperty]
    string _destino = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeAgir), nameof(TextoCherry), nameof(TextoStash), nameof(TextoFila))]
    int _totalMarcados;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeAgir))]
    bool _ocupado;

    [ObservableProperty]
    int _naFila;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemResultadoDireto))]
    string _resultadoDireto = "";

    public bool TemResultadoDireto => ResultadoDireto.Length > 0;

    readonly LeitorDeDetalhes _detalhes;

    public JanelaCherryPickViewModel(
        IProjetos projetos, LeitorDeHistorico leitor, LeitorDeDetalhes detalhes, PreparadorDeCherryPick preparador, CherryPickEmLote cherry,
        StashDeCommitsEmLote stash, ServicoDaFila fila, CoordenadorDeOperacoes coordenador, IServicoDeJanelas janelas, SugestoesDeBranches sugestoes,
        AcoesDeReset reset)
    {
        (_leitor, _preparador, _cherry, _stash, _fila, _coordenador, _janelas, _sugestoes) = (leitor, preparador, cherry, stash, fila, coordenador, janelas, sugestoes);
        _detalhes = detalhes;
        _reset = reset;
        _cargasDeHistorico = new(() => PainelAtual);
        Paineis = [.. projetos.Marcados.Select(p => Criar(p, detalhes))];
        PainelAtual = Paineis.Count > 0 ? Paineis[0] : null;
        _debounce.Tick += (_, _) => { _debounce.Stop(); FiltrarAsync().SemEsperar(); };
        _coordenador.Alterado += AoMudarOperacao;
        _reset.Concluido += AoConcluirReset;
        _fila.Mudou += AoMudarFila;
        NaFila = _fila.Fila.Pendentes;
    }

    public ObservableCollection<string> Sugestoes { get; } = [];

    [ObservableProperty]
    IReadOnlyList<string> _revisoes = [];

    public IReadOnlyList<PainelDeHistorico> Paineis { get; private set; }

    public void ConsultarProjeto(Projeto projeto) => ConsultarProjetos([projeto]);

    public void ConsultarProjetos(IReadOnlyList<Projeto> projetos)
    {
        if (_descartado) return;
        _restaurando = true;
        _consulta = true;
        _carregou = false;
        _debounce.Stop();
        PesquisarEmTodosProjetos = false;
        ResultadoDireto = "";
        _cargasDeHistorico.CancelarPendentes();
        foreach (var anterior in Paineis) anterior.Dispose();
        _filtros.Clear();
        _leituras.Clear();
        Paineis = [.. projetos.Select(projeto => Criar(projeto, _detalhes))];
        OnPropertyChanged(nameof(Paineis));
        PainelAtual = Paineis.Count > 0 ? Paineis[0] : null;
        LadoALado = false;
        LimparFiltros();
        Escopo = "HEAD";
        MostrarMerges = true;
        _restaurando = false;
        OnPropertyChanged(nameof(AbasVisiveis));
        OnPropertyChanged(nameof(PodePesquisarEmTodosProjetos));
    }

    /// <summary>Aviso curto para o canto da janela.</summary>
    public event Action<string, string, Situacao>? Aviso;

    public bool PodeAgir => TotalMarcados > 0 && !Ocupado;

    public string TextoCherry => Textos.Formatar("CherryAplicarAgora", TotalMarcados);

    public string TextoStash => Textos.Formatar("CherryStashBotao", TotalMarcados);

    public string TextoFila => Textos.Formatar("CherryAdicionarAFila", TotalMarcados);

    public bool AbasVisiveis => (_consulta || !LadoALado) && Paineis.Count > 1;

    public bool PodePesquisarEmTodosProjetos => _consulta && Paineis.Count > 1;

    public async Task CarregarAsync()
    {
        if (_descartado) return;
        _carregou = true;
        CarregarRevisoesAsync().SemEsperar();
        if (_consulta)
        {
            await CarregarConsultaAsync(atualizar: true);
            return;
        }
        CarregarSugestoesAsync().SemEsperar();
        var paineis = Paineis;
        await CarregarCherryPickAsync(paineis, atualizarBranches: true);
        if (_descartado || !ReferenceEquals(Paineis, paineis)) return;
        await FiltrarAsync();
    }

    public bool Visivel(PainelDeHistorico painel) => LadoALado || painel == PainelAtual;

    public void AlternarLayout() => LadoALado = !LadoALado;

    public void LimparFiltros() => (Texto, Autor, De, Ate) = ("", "", null, null);

    public void AbrirFila() => _janelas.Abrir(IdDaFila);

    public void Dispose()
    {
        if (_descartado) return;
        _descartado = true;
        _carregou = false;
        _coordenador.Alterado -= AoMudarOperacao;
        _reset.Concluido -= AoConcluirReset;
        _fila.Mudou -= AoMudarFila;
        _cargasDeHistorico.CancelarPendentes();
        foreach (var painel in Paineis) painel.Dispose();
        _debounce.Stop();
    }

    void AoConcluirReset(Projeto projeto) => AtualizarDepoisDoResetAsync(projeto).SemEsperar();

    async Task AtualizarDepoisDoResetAsync(Projeto projeto)
    {
        if (!_carregou || Paineis.FirstOrDefault(p => string.Equals(p.Projeto.Caminho, projeto.Caminho, StringComparison.OrdinalIgnoreCase)) is not { } painel)
            return;

        CarregarRevisoesAsync().SemEsperar();
        if (_consulta)
        {
            _leituras.Remove(painel);
            await CarregarConsultaAsync(painelAlterado: painel);
        }
        else
        {
            await CarregarCherryPickAsync([painel], atualizarBranches: true);
            TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
        }
    }

    void AtualizarVisibilidade()
    {
        foreach (var p in Paineis) p.Visivel = LadoALado || p == PainelAtual;
    }

    PainelDeHistorico Criar(Projeto projeto, LeitorDeDetalhes detalhes)
    {
        var painel = new PainelDeHistorico(projeto, _leitor, detalhes, _consulta);
        painel.MarcacaoMudou += () => TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
        return painel;
    }

    async Task RecarregarAsync()
    {
        await CarregarCherryPickAsync(Paineis);
        TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
    }

    // Cada recarga (depois de um rebase ou de combinar) lia de novo e somava os nomes aos que já estavam na lista.
    async Task CarregarSugestoesAsync()
    {
        var paineis = Paineis;
        var nomes = await _sugestoes.BasesAsync(paineis.Select(p => p.Projeto));
        if (!ReferenceEquals(Paineis, paineis)) return;
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            Sugestoes.Clear();
            foreach (var n in nomes) Sugestoes.Add(n);
        });
    }

    async Task CarregarRevisoesAsync()
    {
        var paineis = Paineis;
        var nomes = await _sugestoes.RevisoesAsync(paineis.Select(p => p.Projeto));
        if (ReferenceEquals(Paineis, paineis)) Revisoes = nomes;
    }

    void AoMudarOperacao() => System.Windows.Application.Current.Dispatcher.InvokeAsync(() => Ocupado = _coordenador.EmAndamento);

    void AoMudarFila() => System.Windows.Application.Current.Dispatcher.InvokeAsync(() => NaFila = _fila.Fila.Pendentes);
}
