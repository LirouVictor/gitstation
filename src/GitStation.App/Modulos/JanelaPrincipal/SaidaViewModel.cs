using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// A Saída (console): linhas por tipo, recolher/abrir (abre sozinha em erro), divisória arrastável e a altura que cabe à
/// grade e à Saída. Eventos de qualquer thread voltam para a tela pelo contexto de sincronização capturado na criação.
/// </summary>
public sealed partial class SaidaViewModel : ObservableObject, IDisposable
{
    const int MaximoDeLinhas = 5000;

    readonly SaidaDeOperacoes _saida;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly AtividadeDaSessao? _atividade;
    readonly IPreferenciasDeAparencia? _aparencia;
    readonly TimeProvider _relogio;
    readonly SynchronizationContext? _tela = SynchronizationContext.Current;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    bool _recolhida;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    double _alturaPreferida;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    double _alturaDisponivel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    int _linhasDaGrade;

    // Medidas reais da grade (a tela informa depois de desenhar). Com as constantes, o cabeçalho real (~40 px) passava das
    // 34 px previstas e a última linha ficava cortada, com barra de rolagem, quando havia poucos projetos.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    double _alturaDoCabecalho = CalculoDeAlturas.AlturaDoCabecalho;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    double _alturaDaLinha = CalculoDeAlturas.AlturaDaLinha;

    /// <summary>Opção "Saída recolhida em faixa": recolhida, a faixa é mais alta e mostra o resumo da última operação.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    bool _emFaixa;

    /// <summary>Espaço reservado no pé da grade para a barra de ações flutuante.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alturas), nameof(AlturaDaGrade), nameof(AlturaDaSaida))]
    double _folgaDaGrade;

    [ObservableProperty]
    string _faixaTitulo = "";

    [ObservableProperty]
    string _faixaQuando = "";

    [ObservableProperty]
    IReadOnlyList<EtiquetaVisual> _faixaEtiquetas = [];

    [ObservableProperty]
    LinhaDeSaida? _ultimaLinha;

    [ObservableProperty]
    bool _detalhada;

    // Recolhida só porque a Atividade está vazia (não é preferência): a primeira operação abre; abrir ou fechar à mão desfaz.
    bool _recolhidaPorVazio;

    public SaidaViewModel(
        SaidaDeOperacoes saida, PreferenciasDaJanelaServico preferencias, AtividadeDaSessao? atividade = null,
        IPreferenciasDeAparencia? aparencia = null, TimeProvider? relogio = null)
    {
        (_saida, _preferencias, _atividade, _aparencia) = (saida, preferencias, atividade, aparencia);
        _relogio = relogio ?? TimeProvider.System;
        _emFaixa = aparencia?.Valor.SaidaEmFaixa ?? false;
        _recolhida = RecolhidaAoAbrir();
        _alturaPreferida = preferencias.Valor.AlturaDaSaida;
        _detalhada = _saida.DetalharGit = preferencias.Valor.SaidaDetalhada;
        foreach (var linha in saida.Linhas.TakeLast(MaximoDeLinhas)) Linhas.Add(linha);
        UltimaLinha = Linhas.LastOrDefault();
        saida.Adicionada += AoAdicionar;
        saida.Limpa += AoLimpar;
        if (atividade is not null) atividade.Mudou += AoMudarAtividade;
        if (aparencia is not null) aparencia.Alterado += AoMudarAparencia;
        AtualizarFaixa();
    }

    public ObservableCollection<LinhaDeSaida> Linhas { get; } = [];

    public AlturasDaTela Alturas => CalculoDeAlturas.Calcular(AlturaDisponivel, LinhasDaGrade, AlturaPreferida, Recolhida, AlturaDoCabecalho, AlturaDaLinha,
        EmFaixa ? CalculoDeAlturas.SaidaEmFaixa : CalculoDeAlturas.SaidaRecolhida, FolgaDaGrade);

    public double AlturaDaGrade => Alturas.Grade;

    public double AlturaDaSaida => Alturas.Saida;

    /// <summary>Texto da Saída para o botão Copiar; a tela entrega à área de transferência.</summary>
    public event Action<string>? Copiar;

    public void Dispose()
    {
        _saida.Adicionada -= AoAdicionar;
        _saida.Limpa -= AoLimpar;
        if (_atividade is not null) _atividade.Mudou -= AoMudarAtividade;
        if (_aparencia is not null) _aparencia.Alterado -= AoMudarAparencia;
    }

    [RelayCommand]
    public void Alternar()
    {
        _recolhidaPorVazio = false;
        Recolhida = !Recolhida;
        _preferencias.Alterar(p => p with { SaidaRecolhida = Recolhida });
    }

    [RelayCommand]
    void CopiarTudo() => Copiar?.Invoke(_saida.Texto());

    [RelayCommand]
    void Limpar() => _saida.Limpar();

    partial void OnDetalhadaChanged(bool value)
    {
        _saida.DetalharGit = value;
        _preferencias.Alterar(p => p with { SaidaDetalhada = value });
    }

    /// <summary>A divisória foi arrastada: positivo = para baixo (Saída menor). Arrastar com a Saída recolhida a abre.</summary>
    public void Arrastar(double deslocamento)
    {
        if (Recolhida) Alternar();
        AlturaPreferida = CalculoDeAlturas.AposArrastar(Alturas.Saida, deslocamento, AlturaDisponivel, AlturaDoCabecalho, AlturaDaLinha, FolgaDaGrade);
    }

    public void ConcluirArrasto() => _preferencias.Alterar(p => p with { AlturaDaSaida = AlturaPreferida });

    void AoAdicionar(LinhaDeSaida linha) => NaTela(() =>
    {
        Linhas.Add(linha);
        while (Linhas.Count > MaximoDeLinhas) Linhas.RemoveAt(0);
        UltimaLinha = linha;
        if (_atividade?.Ultimo is null) AtualizarFaixa();
        if (linha.Tipo == TipoDeLinha.Erro && Recolhida) Alternar();
    });

    void AoLimpar() => NaTela(() =>
    {
        Linhas.Clear();
        UltimaLinha = null;
        AtualizarFaixa();
    });

    /// <summary>Recalcula o texto da faixa ("há 3 min" envelhece: a tela chama de tempos em tempos).</summary>
    public void AtualizarFaixa()
    {
        if (_atividade?.Ultimo is not { } ultimo)
        {
            (FaixaTitulo, FaixaQuando, FaixaEtiquetas) = (UltimaLinha?.Texto ?? Textos.Ler("FaixaSemOperacao"), "", []);
            return;
        }

        FaixaTitulo = ultimo.Operacao;
        FaixaQuando = DataRelativa.Texto(ultimo.Quando, _relogio.GetUtcNow());
        FaixaEtiquetas = ApresentacaoDaAtividade.Etiquetas(ultimo);
    }

    /// <summary>"Abrir log" da faixa e item da Atividade: abre a Saída se estiver recolhida.</summary>
    public void Abrir()
    {
        if (Recolhida) Alternar();
    }

    void AoMudarAtividade() => NaTela(() =>
    {
        AtualizarFaixa();
        if (_recolhidaPorVazio && _atividade?.Historico.Count > 0) (_recolhidaPorVazio, Recolhida) = (false, false);
    });

    /// <summary>
    /// Em faixa, começa recolhida a cada abertura (sem gravar: desligar a opção volta ao que estava). Sem nenhuma operação na Atividade,
    /// também: o painel vazio tomava metade da altura da grade. O cabeçalho, com o seletor e o botão de abrir, fica à vista.
    /// </summary>
    bool RecolhidaAoAbrir()
    {
        _recolhidaPorVazio = !EmFaixa && !_preferencias.Valor.SaidaRecolhida && _atividade is { Historico.Count: 0 };
        return EmFaixa || _preferencias.Valor.SaidaRecolhida || _recolhidaPorVazio;
    }

    void AoMudarAparencia(PreferenciasDeAparencia p) => NaTela(() =>
    {
        if (p.SaidaEmFaixa == EmFaixa) return;
        EmFaixa = p.SaidaEmFaixa;
        if (EmFaixa && !Recolhida) Recolhida = true;
        else if (!EmFaixa) Recolhida = RecolhidaAoAbrir();
    });

    void NaTela(Action acao)
    {
        if (_tela is null || SynchronizationContext.Current == _tela) acao();
        else _tela.Post(_ => acao(), null);
    }
}
