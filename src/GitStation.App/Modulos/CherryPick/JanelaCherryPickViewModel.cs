using GitStation.Core.Comandos;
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
        Paineis = [.. projetos.Marcados.Select(p => Criar(p, detalhes))];
        PainelAtual = Paineis.Count > 0 ? Paineis[0] : null;
        _debounce.Tick += (_, _) => { _debounce.Stop(); Filtrar(); };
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
        _restaurando = true;
        _consulta = true;
        _carregou = false;
        _debounce.Stop();
        PesquisarEmTodosProjetos = false;
        ResultadoDireto = "";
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
        _carregou = true;
        CarregarRevisoesAsync().SemEsperar();
        if (_consulta)
        {
            await CarregarConsultaAsync(atualizar: true);
            return;
        }
        CarregarSugestoesAsync().SemEsperar();
        await Task.WhenAll(Paineis.Select(p => p.CarregarAsync(Escopo, MostrarMerges, atualizarBranches: true)));
        Filtrar();
    }

    public bool Visivel(PainelDeHistorico painel) => LadoALado || painel == PainelAtual;

    public void AlternarLayout() => LadoALado = !LadoALado;

    public void LimparFiltros() => (Texto, Autor, De, Ate) = ("", "", null, null);

    public async Task AplicarAgoraAsync()
    {
        var destino = Destino.Trim();
        var planos = await MontarPlanosAsync(destino);
        if (planos.Count == 0) return;
        ResultadoDireto = "";
        var resultado = await _coordenador.ExecutarAsync(_cherry, new OpcoesDeCherryPick(planos, destino));
        ResultadoDireto = DescreverResultadoDireto(resultado);
        if (resultado is not { EhOk: true })
        {
            AvisarSemResumo("Cherry-pick", resultado);
            return;
        }

        var caminhos = resultado.Valor.Itens.Select(item => item.Projeto.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await Task.WhenAll(Paineis.Where(p => caminhos.Contains(p.Projeto.Caminho))
            .Select(p => p.CarregarAsync(Escopo, MostrarMerges, atualizarBranches: true)));
        TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
    }

    internal static string DescreverResultadoDireto(Core.Resultado<ResumoDoLote<ResultadoDeCherryPick>>? resultado)
    {
        if (resultado is null) return Textos.Ler("FilaOutraOperacao");
        if (!resultado.EhOk)
            return resultado.Erro == Core.Erro.Cancelado ? Textos.Ler("CherryCancelado") : resultado.Erro.ToString();

        var resumo = resultado.Valor;
        var aplicados = resumo.Itens.Sum(i => i.Resultado.Dados?.Aplicados ?? 0);
        var pulados = resumo.Itens.Sum(i => i.Resultado.Dados?.Pulados ?? 0);
        var naoExecutados = resumo.Itens.Sum(i => i.Resultado.Dados?.NaoExecutados ?? 0);
        var texto = Core.Plural.De(aplicados, "CommitsAplicados");
        if (pulados > 0) texto += $" · {Core.Plural.De(pulados, "Pulados")}";
        if (naoExecutados > 0) texto += $" · {Core.Plural.De(naoExecutados, "NaoExecutados")}";
        if (resumo.Erros > 0 || resumo.Avisos > 0 || resumo.Interrompido)
            texto += " · " + Textos.Formatar("VejaDetalhesNaSaida", Core.Saida.FormatadorDeResumo.Totais(resumo));
        return texto;
    }

    public async Task GuardarEmStashAsync()
    {
        var planos = await MontarPlanosAsync(Destino);
        if (planos.Count == 0) return;
        ResultadoDireto = "";
        var resultado = await _coordenador.ExecutarAsync(_stash, new OpcoesDeStashDeCommits(planos));
        ResultadoDireto = DescreverResultadoDoStash(resultado);
        if (resultado is not { EhOk: true }) AvisarSemResumo(Textos.Ler("CherryStashDeCommits"), resultado);
    }

    internal static string DescreverResultadoDoStash(Core.Resultado<ResumoDoLote<ResultadoDeStashDeCommits>>? resultado)
    {
        if (resultado is null) return Textos.Ler("FilaOutraOperacao");
        if (!resultado.EhOk)
            return resultado.Erro == Core.Erro.Cancelado ? Textos.Ler("CherryStashCancelado") : resultado.Erro.ToString();

        var resumo = resultado.Valor;
        var criados = resumo.Itens.Sum(i => i.Resultado.Dados?.Criados ?? 0);
        var texto = Core.Plural.De(criados, "StashesCriados");
        if (resumo.Erros > 0 || resumo.Avisos > 0 || resumo.Interrompido)
            texto += " · " + Textos.Formatar("VejaDetalhesNaSaida", Core.Saida.FormatadorDeResumo.Totais(resumo));
        return texto;
    }

    public async Task AdicionarAFilaAsync()
    {
        var novos = new List<ItemDaFila>();
        foreach (var painel in Paineis)
        {
            var marcados = painel.Marcados;
            if (marcados.Count == 0) continue;
            var origens = await _leitor.OndeEstaoAsync(painel.Projeto.Caminho, marcados.Select(c => c.Hash), painel.Mapa);
            novos.AddRange(marcados.Select(commit => LeitorDeDetalhes.ParaItem(painel.Projeto, commit, origens[commit.Hash])));
        }

        if (novos.Count == 0) return;
        var entrou = _fila.Adicionar(novos);
        if (entrou < 0) Aviso?.Invoke(Textos.Ler("InterfaceFilaDeCherryPick"), Textos.Ler("CherryFilaRodando"), Situacao.Aviso);
        else
        {
            foreach (var painel in Paineis) painel.DesmarcarTudo();
            Aviso?.Invoke(Textos.Ler("InterfaceFilaDeCherryPick"), entrou == novos.Count ? Textos.Formatar("CherryNaFila", Core.Plural.De(entrou, "Commits")) : Textos.Formatar("CherryNaFilaJaEstavam", Core.Plural.De(entrou, "Commits"), novos.Count - entrou), Situacao.Ok);
        }
    }

    public void AbrirFila() => _janelas.Abrir(IdDaFila);

    public void Dispose()
    {
        _coordenador.Alterado -= AoMudarOperacao;
        _reset.Concluido -= AoConcluirReset;
        _fila.Mudou -= AoMudarFila;
        foreach (var painel in Paineis) painel.Dispose();
        _debounce.Stop();
    }

    partial void OnTextoChanged(string value) => Reagendar();

    partial void OnPesquisarEmTodosProjetosChanging(bool value)
    {
        if (value && !_restaurando && PainelAtual is { } painel)
            _filtros[painel] = FiltrosAtuais();
    }

    // Desmarcar devolve à aba atual os filtros que ela tinha antes da pesquisa em todos os projetos.
    partial void OnPesquisarEmTodosProjetosChanged(bool value)
    {
        if (_restaurando) return;
        if (!value && PainelAtual is { } painel) Restaurar(EstadoDaAba(painel));
        Reagendar();
    }

    partial void OnAutorChanged(string value) => Reagendar();

    partial void OnDeChanged(DateTime? value) => Reagendar();

    partial void OnAteChanged(DateTime? value) => Reagendar();

    partial void OnEscopoChanged(string value) => AoMudarEscopo();

    partial void OnMostrarMergesChanged(bool value) => AoMudarEscopo();

    void AoMudarEscopo()
    {
        if (_restaurando) return;
        if (!_consulta) RecarregarAsync().SemEsperar();
        else if (_carregou) CarregarConsultaAsync().SemEsperar();
    }

    partial void OnLadoALadoChanged(bool value)
    {
        OnPropertyChanged(nameof(AbasVisiveis));
        AtualizarVisibilidade();
        if (_consulta && _carregou) CarregarConsultaAsync().SemEsperar();
    }

    partial void OnPainelAtualChanging(PainelDeHistorico? oldValue, PainelDeHistorico? newValue)
    {
        if (_consulta && !_restaurando && !PesquisarEmTodosProjetos && oldValue is not null) _filtros[oldValue] = FiltrosAtuais();
    }

    partial void OnPainelAtualChanged(PainelDeHistorico? value)
    {
        AtualizarVisibilidade();
        if (!_consulta || _restaurando || value is null) return;
        // Na pesquisa em todos os projetos os filtros valem para todas as abas: trocar de aba não mexe neles.
        if (!PesquisarEmTodosProjetos) Restaurar(EstadoDaAba(value));
        if (_carregou) CarregarConsultaAsync().SemEsperar();
    }

    void Restaurar(FiltrosDaAba estado)
    {
        _restaurando = true;
        (Texto, Autor, De, Ate) = (estado.Filtro.Texto, estado.Filtro.Autor, estado.Filtro.De, estado.Filtro.Ate);
        (Escopo, MostrarMerges) = (estado.Escopo, estado.Merges);
        _restaurando = false;
    }

    FiltrosDaAba EstadoDaAba(PainelDeHistorico painel) => _filtros.GetValueOrDefault(painel) ?? new(new());

    FiltrosDaAba FiltrosAtuais() => new(new(Texto, Autor, De, Ate), Escopo, MostrarMerges);

    /// <summary>As abas ocultas só leem na pesquisa em todos os projetos e quando há o que procurar, para o resultado já estar lá.</summary>
    internal static bool LerAbasOcultas(bool emTodos, FiltrosDaAba atuais) =>
        emTodos && (atuais.Filtro != new FiltroHistorico() || atuais.Escopo.Trim() != "HEAD");

    Task CarregarConsultaAsync(bool atualizar = false, PainelDeHistorico? painelAlterado = null)
    {
        if (PainelAtual is null) return Task.CompletedTask;
        var atuais = FiltrosAtuais();
        if (!PesquisarEmTodosProjetos) _filtros[PainelAtual] = atuais;
        var buscarNasAbasOcultas = LerAbasOcultas(PesquisarEmTodosProjetos, atuais);
        return Task.WhenAll(Paineis.Where(p => painelAlterado is null || p == painelAlterado).Select(async painel =>
        {
            // Com "Pesquisar em todos os projetos", todas as abas usam os filtros da tela, branch incluída; sem ele, cada uma os seus.
            var estado = PesquisarEmTodosProjetos ? atuais : EstadoDaAba(painel);
            painel.Filtrar(estado.Filtro);
            if (!buscarNasAbasOcultas && !Visivel(painel)) return;
            var chave = (estado.Escopo, estado.Merges, Completo: estado.Filtro != new FiltroHistorico());
            var jaLido = _leituras.TryGetValue(painel, out var anterior);
            if (!atualizar && jaLido && anterior == chave) return;
            _leituras[painel] = chave;
            await painel.CarregarAsync(chave.Escopo, chave.Merges, atualizarBranches: atualizar || !jaLido);
        }));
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
            await painel.CarregarAsync(Escopo, MostrarMerges, atualizarBranches: true);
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
        await Task.WhenAll(Paineis.Select(p => p.CarregarAsync(Escopo, MostrarMerges)));
        TotalMarcados = Paineis.Sum(p => p.QuantidadeMarcados);
    }

    void Reagendar()
    {
        if (_restaurando) return;
        _debounce.Stop();
        _debounce.Start();
    }

    void Filtrar()
    {
        if (_consulta)
        {
            if (_carregou) CarregarConsultaAsync().SemEsperar();
            return;
        }
        var filtro = new FiltroHistorico(Texto, Autor, De, Ate);
        foreach (var painel in Paineis) painel.Aplicar(filtro);
    }

    async Task<IReadOnlyList<PlanoDeCherryPick>> MontarPlanosAsync(string destino)
    {
        var planos = new List<PlanoDeCherryPick>();
        foreach (var painel in Paineis.Where(p => p.QuantidadeMarcados > 0))
            planos.Add(await _preparador.DeCommitsAsync(painel.Projeto, painel.Marcados, destino, painel.Mapa));
        return planos;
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

    void AvisarSemResumo<T>(string titulo, Core.Resultado<ResumoDoLote<T>>? resultado)
    {
        var situacao = resultado is { EhOk: false } falha && falha.Erro != Core.Erro.Cancelado ? Situacao.Erro : Situacao.Aviso;
        Aviso?.Invoke(titulo, ResultadoDireto, situacao);
    }
}
