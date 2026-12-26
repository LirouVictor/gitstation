using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Localizacao;
using GitStation.Core.Configuracoes;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Fetch;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>De onde vêm os projetos, em uma frase para a barra de status ("--projetos &lt;pasta&gt;", raiz ou lista própria).</summary>
public sealed record OrigemDosProjetos(string? Texto = null);

/// <summary>
/// Junta as partes da janela principal e cuida da barra de status: mensagem, progresso, "Parar após o projeto atual", versão do git,
/// modo SSH e fetch automático. A situação é relida ao terminar cada operação.
/// </summary>
public sealed partial class JanelaPrincipalViewModel : ObservableObject, IDisposable
{
    readonly CoordenadorDeOperacoes _coordenador;
    readonly IProjetos _projetos;
    readonly FetchSilencioso _fetchSilencioso;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly TimeProvider _relogio;
    readonly SynchronizationContext? _tela = SynchronizationContext.Current;
    bool _emOperacaoAnterior;
    readonly ServicoDeConfiguracoes? _configuracoes;
    readonly AgendaDoFetch _agenda;

    IReadOnlyList<Core.Estado.EstadoDoProjeto> _pendencias = [];

    public IndicadorDeProcessos Indicador => IndicadorDeProcessos.Criar(_pendencias,
        EmOperacao ? Mensagem : "", BuscandoFetch, Grade.Lendo);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Indicador))]
    string _mensagem = Textos.Ler("Pronto");

    [ObservableProperty]
    string _versaoDoGit = "";

    /// <summary>Git abaixo da versão mínima: cartão no topo, uma vez por abertura do app, até dispensar. Vazio, não aparece.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAvisoDoGit))]
    string _avisoDoGit = "";

    public bool TemAvisoDoGit => AvisoDoGit.Length > 0;

    [ObservableProperty]
    string _modoSsh = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Indicador))]
    bool _emOperacao;

    [ObservableProperty]
    string _textoDoProgresso = "";

    [ObservableProperty]
    double _fracaoDoProgresso;

    [ObservableProperty]
    bool _pararSolicitado;

    [ObservableProperty]
    bool _cancelamentoSolicitado;

    /// <summary>"Parar após o projeto atual" só faz sentido com outro projeto depois deste.</summary>
    [ObservableProperty]
    bool _temProximoProjeto;

    /// <summary>No lote em paralelo há vários "atuais": o botão diz que só os próximos deixam de começar.</summary>
    [ObservableProperty]
    string _textoDoParar = Textos.Ler("PararAposAtual");

    /// <summary>Cartão Fetch automático: "próximo em N min", "buscando..." ou "desligado".</summary>
    [ObservableProperty]
    string _textoDoFetch = "";

    /// <summary>Quanto do intervalo do fetch automático já passou (o anel em volta do ícone).</summary>
    [ObservableProperty]
    double _fracaoDoFetch;

    /// <summary>Próximo disparo do temporizador do fetch automático; nulo quando desligado.</summary>
    public DateTimeOffset? ProximoFetch => _agenda.Proximo;

    /// <summary>Intervalo do fetch automático em uso (Configurações &gt; Git).</summary>
    public TimeSpan IntervaloDoFetch => _agenda.Intervalo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Indicador))]
    bool _buscandoFetch;

    public JanelaPrincipalViewModel(
        GradeDeProjetosViewModel grade, BarraLateralViewModel barraLateral, SaidaViewModel saida, BarraDeAcoesViewModel acoes,
        CoordenadorDeOperacoes coordenador, IProjetos projetos, IConfiguracaoDeProjetos configuracao, FetchSilencioso fetchSilencioso,
        InformacoesDoAmbiente ambiente, PreferenciasDaJanelaServico preferencias, OrigemDosProjetos origem, TimeProvider? relogio = null,
        ServicoDeConfiguracoes? configuracoes = null)
    {
        (Grade, BarraLateral, Saida, Acoes) = (grade, barraLateral, saida, acoes);
        (_coordenador, _projetos, _fetchSilencioso, _preferencias) = (coordenador, projetos, fetchSilencioso, preferencias);
        _relogio = relogio ?? TimeProvider.System;
        _configuracoes = configuracoes;
        _agenda = new AgendaDoFetch(_relogio, () => NaTela(AoDispararFetch));
        if (_configuracoes is not null) _configuracoes.Alterado += AoMudarConfiguracoes;
        OrigemDosProjetos = origem.Texto ?? (configuracao.Catalogo.Raiz.Length > 0 ? Textos.Formatar("OrigemProjetosRaiz", configuracao.Catalogo.Raiz) : Textos.Ler("OrigemProjetosLista"));
        FetchAutomatico = preferencias.Valor.FetchAutomatico;
        _coordenador.Alterado += AoMudarOperacao;
        _projetos.Alterado += AoMudarSelecao;
        Grade.Lida += () =>
        {
            _pendencias = [.. Grade.PendenciasGit.Select(i => i.Situacao!.Estado)];
            BarraLateral.AtualizarSaude(Grade.Saude());
            BarraLateral.AtualizarStashes(Grade.Stashes(), _relogio.GetUtcNow());
            BarraLateral.AtualizarBranchesParaLimpar(Grade.ParaLimpar());
        };
        // O cartão Esquecidos fica para o fim (Lida): montado a cada lote, cresceria na tela e custaria ~30 ms a mais no lote da abertura.
        Grade.LoteLido += () => BarraLateral.AtualizarSaude(Grade.Saude());
        // Uma vez por filtragem (o Filtrar avisa LinhasEquivalentes no fim), não a cada linha que entra ou sai: cada troca
        // recalcula a altura da grade e da Saída.
        Grade.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GradeDeProjetosViewModel.Lendo)) OnPropertyChanged(nameof(Indicador));
            if (e.PropertyName == nameof(GradeDeProjetosViewModel.LinhasEquivalentes)) Saida.LinhasDaGrade = Grade.LinhasEquivalentes;
        };
        Saida.LinhasDaGrade = Grade.LinhasEquivalentes;
        AtualizarMensagemDeSelecao();
        CarregarAmbienteAsync(ambiente).SemEsperar();
        ConfigurarTemporizador();
    }

    public GradeDeProjetosViewModel Grade { get; }

    public BarraLateralViewModel BarraLateral { get; }

    public SaidaViewModel Saida { get; }

    public BarraDeAcoesViewModel Acoes { get; }

    public string OrigemDosProjetos { get; }

    public bool FetchAutomatico
    {
        get => _preferencias.Valor.FetchAutomatico;
        set
        {
            if (value == _preferencias.Valor.FetchAutomatico) return;
            _preferencias.Alterar(p => p with { FetchAutomatico = value });
            OnPropertyChanged();
            ConfigurarTemporizador();
        }
    }

    public void Dispose()
    {
        _coordenador.Alterado -= AoMudarOperacao;
        _projetos.Alterado -= AoMudarSelecao;
        if (_configuracoes is not null) _configuracoes.Alterado -= AoMudarConfiguracoes;
        _agenda.Dispose();
    }

    /// <summary>Releitura periódica dos tempos relativos ("há 3 min") da faixa da Saída e da contagem do fetch.</summary>
    public void AtualizarTempos()
    {
        Saida.AtualizarFaixa();
        AtualizarContagemDoFetch();
    }

    void AtualizarContagemDoFetch() => (TextoDoFetch, FracaoDoFetch) =
        ContagemDoFetch.Calcular(FetchAutomatico, BuscandoFetch, ProximoFetch, _relogio.GetUtcNow(), _agenda.Intervalo);

    [RelayCommand]
    void PararAposOAtual() => _coordenador.PararApos();

    [RelayCommand]
    void CancelarAgora() => _coordenador.Cancelar();

    [RelayCommand]
    void DispensarAvisoDoGit() => AvisoDoGit = "";

    /// <summary>Mensagem pontual da barra de status (aviso do canto também passa por aqui).</summary>
    public void Informar(string texto) => Mensagem = texto;

    /// <summary>Um passo do fetch automático: em segundo plano, sem diálogo, nunca durante operação.</summary>
    public async Task FetchAutomaticoAgoraAsync()
    {
        if (_coordenador.EmAndamento || _projetos.Todos.Count == 0) return;
        Mensagem = Textos.Ler("FetchAutomaticoConsultando");
        BuscandoFetch = true;
        AtualizarContagemDoFetch();
        int falhas;
        try
        {
            falhas = await _fetchSilencioso.ExecutarAsync(_projetos.Todos);
            await Grade.LerAsync();
        }
        finally
        {
            BuscandoFetch = false;
            AtualizarContagemDoFetch();
        }

        var hora = _relogio.GetLocalNow();
        Mensagem = falhas switch
        {
            0 => Textos.Formatar("FetchAutomaticoHorario", hora),
            1 => Textos.Formatar("FetchAutomaticoFalhouUm", hora, falhas),
            _ => Textos.Formatar("FetchAutomaticoFalharam", hora, falhas),
        };
    }

    void AoMudarOperacao() => NaTela(() =>
    {
        EmOperacao = _coordenador.EmAndamento;
        PararSolicitado = _coordenador.PararSolicitado;
        CancelamentoSolicitado = _coordenador.CancelamentoSolicitado;
        var passo = _coordenador.Passo;
        if (_coordenador.Paralelo) MostrarProgressoParalelo(passo);
        else
        {
            FracaoDoProgresso = passo is null || passo.Total == 0 ? 0 : (double)(passo.Fase == FaseDoProjeto.Terminou ? passo.Indice : passo.Indice - 1) / passo.Total;
            TextoDoProgresso = passo is null ? _coordenador.Operacao : $"{_coordenador.Operacao}: {passo.Indice}/{passo.Total} {passo.Projeto}";
            TemProximoProjeto = passo is not null && passo.Indice < passo.Total;
        }
        TextoDoParar = Textos.Ler(_coordenador.Paralelo ? "NaoIniciarProximos" : "PararAposAtual");
        if (EmOperacao) Mensagem = CancelamentoSolicitado ? Textos.Formatar("OperacaoCancelando", _coordenador.Operacao)
            : PararSolicitado ? Textos.Formatar(_coordenador.Paralelo ? "OperacaoTerminandoEmAndamento" : "OperacaoParandoAposAtual", _coordenador.Operacao)
            : TextoDoProgresso;
        else if (_emOperacaoAnterior) TerminouAsync().SemEsperar();
        _emOperacaoAnterior = EmOperacao;
    });

    void MostrarProgressoParalelo(EventoDeProgresso? passo)
    {
        var total = passo?.Total ?? _coordenador.ProjetosDaOperacao.Count;
        var (concluidos, emCurso) = (_coordenador.Concluidos, _coordenador.EmCurso.Count);
        FracaoDoProgresso = total == 0 ? 0 : (double)concluidos / total;
        TextoDoProgresso = Textos.Formatar("ProgressoEmParalelo", _coordenador.Operacao, concluidos, total, emCurso);
        TemProximoProjeto = concluidos + emCurso < total;
    }

    async Task TerminouAsync()
    {
        Mensagem = Localizacao.Textos.Ler("AtualizandoSituacao");
        await Grade.LerAsync(_coordenador.ProjetosDaOperacao);
        AtualizarMensagemDeSelecao();
    }

    void AoMudarSelecao(object? origem, EventArgs e) => NaTela(() =>
    {
        if (!_coordenador.EmAndamento && !Grade.Lendo) AtualizarMensagemDeSelecao();
    });

    void AtualizarMensagemDeSelecao() =>
        Mensagem = _projetos.Marcados.Count switch
        {
            0 => Localizacao.Textos.Ler("ProntoMarqueProjetos"),
            1 => Localizacao.Textos.Ler("ProjetoMarcado"),
            var n => Localizacao.Textos.Formatar("ProjetosMarcados", n),
        };

    async Task CarregarAmbienteAsync(InformacoesDoAmbiente ambiente)
    {
        var versao = await ambiente.VersaoDoGitAsync();
        VersaoDoGit = versao.Exibicao;
        if (versao.AbaixoDaMinima) AvisoDoGit = Textos.Formatar("AvisoGitAntigo", versao.Texto, VersaoGit.Minima);
        ModoSsh = await ambiente.ModoSshAsync();
    }

    void ConfigurarTemporizador()
    {
        _agenda.Configurar(FetchAutomatico, IntervaloConfigurado());
        AtualizarContagemDoFetch();
    }

    void AoDispararFetch()
    {
        _agenda.Avancar();
        FetchAutomaticoAgoraAsync().SemEsperar();
    }

    TimeSpan IntervaloConfigurado() => _configuracoes is null ? _agenda.Intervalo : AgendaDoFetch.IntervaloDe(_configuracoes.Atual);

    // Intervalo novo em Configurações > Git: a contagem recomeça agora, sem reiniciar o app.
    void AoMudarConfiguracoes(object? origem, EventArgs e) => NaTela(() =>
    {
        if (IntervaloConfigurado() != _agenda.Intervalo) ConfigurarTemporizador();
    });

    void NaTela(Action acao)
    {
        if (_tela is null || SynchronizationContext.Current == _tela) acao();
        else _tela.Post(_ => acao(), null);
    }
}
