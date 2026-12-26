using GitStation.App.Localizacao;
using GitStation.Core;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.Core.CherryPick;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Um passo da linha do tempo: o item da fila e como ele se mostra.</summary>
public sealed class PassoDaFila(ItemDaFila item) : ObservableObject
{
    public ItemDaFila Item { get; } = item;

    public EstadoDoItem Estado => Item.Estado;

    public string Titulo => $"{Item.Curto}  {Item.Assunto}";

    public string Projeto => Item.Projeto;

    public string Situacao => Juntar(Rotulo(Item.Estado), Item.Estado == EstadoDoItem.Pendente ? "" : Item.Detalhe);

    /// <summary>
    /// Rótulo e detalhe sem repetir a palavra: "Aplicado" + "aplicado com solução manual" vira "Aplicado com solução manual";
    /// "Conflito" + "1 arquivo em conflito" vira só "1 arquivo em conflito".
    /// </summary>
    public static string Juntar(string rotulo, string detalhe)
    {
        if (detalhe.Length == 0) return rotulo;
        if (detalhe.Contains(rotulo, StringComparison.OrdinalIgnoreCase))
            return char.ToUpper(detalhe[0], System.Globalization.CultureInfo.CurrentCulture) + detalhe[1..];
        return $"{rotulo}: {detalhe}";
    }

    public string Origem => Item.Origem.Length > 0 ? $"{Item.Autor} · {Item.Data} · {Item.Origem}" : $"{Item.Autor} · {Item.Data}";

    public bool Pendente => Item.Estado == EstadoDoItem.Pendente;

    public void Atualizar() => OnPropertyChanged(string.Empty);

    static string Rotulo(EstadoDoItem estado) => estado switch
    {
        EstadoDoItem.Pendente => Textos.Ler("FilaItemPendente"),
        EstadoDoItem.Aplicando => Textos.Ler("FilaItemAplicando"),
        EstadoDoItem.Aplicado => Textos.Ler("FilaItemAplicado"),
        EstadoDoItem.Pulado => Textos.Ler("FilaItemPulado"),
        EstadoDoItem.Conflito => Textos.Ler("FilaItemConflito"),
        EstadoDoItem.Erro => Textos.Ler("FilaItemErro"),
        _ => Textos.Ler("FilaItemDesfeito"),
    };
}

/// <summary>
/// Janela da fila: monta, roda e acompanha a fila. Cada decisão depois de uma pausa vai para o <see cref="ControleDaFila"/>;
/// aqui só há o encadeamento tela, motor e aviso.
/// </summary>
public sealed partial class FilaViewModel : ObservableObject, IDisposable
{
    readonly ServicoDaFila _servico;
    readonly ControleDaFila _controle;
    readonly FilaDeCherryPickEmLote _operacao;
    readonly CoordenadorDeOperacoes _coordenador;
    readonly IServicoDeDialogos _dialogos;
    readonly SugestoesDeBranches _sugestoes;
    bool _carregando;

    [ObservableProperty]
    string _destino = "";

    [ObservableProperty]
    bool _backup = true;

    [ObservableProperty]
    bool _atualizarDestino = true;

    [ObservableProperty]
    int _total;

    [ObservableProperty]
    int _aplicados;

    [ObservableProperty]
    int _pulados;

    [ObservableProperty]
    int _pendentes;

    [ObservableProperty]
    double _progresso;

    [ObservableProperty]
    string _textoDoEstado = "";

    [ObservableProperty]
    PassoDaFila? _pausadoEm;

    [ObservableProperty]
    string _mensagem = "";

    [ObservableProperty]
    bool _voltarAoAbortar;

    [ObservableProperty]
    bool _rodando;

    [ObservableProperty]
    PassoDaFila? _selecionado;

    public FilaViewModel(
        ServicoDaFila servico, ControleDaFila controle, FilaDeCherryPickEmLote operacao, CoordenadorDeOperacoes coordenador,
        IServicoDeDialogos dialogos, SugestoesDeBranches sugestoes)
    {
        (_servico, _controle, _operacao, _coordenador, _dialogos, _sugestoes) = (servico, controle, operacao, coordenador, dialogos, sugestoes);
        _servico.Mudou += AoMudar;
        _coordenador.Alterado += AoMudar;
        Sincronizar();
        CarregarSugestoesAsync().SemEsperar();
    }

    public ObservableCollection<PassoDaFila> Passos { get; } = [];

    public ObservableCollection<string> Sugestoes { get; } = [];

    /// <summary>Pede à janela o editor de conflito do módulo Diff para esta pasta.</summary>
    public event Action<string>? PediuResolverAqui;

    public bool Pausada => PausadoEm is not null;

    public bool PodeEditar => !Rodando && !Pausada;

    public bool PodeIniciar => !Rodando && !Pausada && Pendentes > 0 && Destino.Trim().Length > 0;

    public bool PodeLimpar => !Rodando && !Pausada && Total > 0;

    public bool EhErro => PausadoEm?.Estado == EstadoDoItem.Erro;

    public string ListaDeArquivos => PausadoEm is null ? "" : string.Join("\n", PausadoEm.Item.Arquivos);

    public void Dispose()
    {
        _servico.Mudou -= AoMudar;
        _coordenador.Alterado -= AoMudar;
    }

    public async Task IniciarAsync()
    {
        if (!PodeIniciar) return;
        Mensagem = "";
        var resultado = await _coordenador.ExecutarAsync(_operacao, new OpcoesDaFila(() => _coordenador.PararSolicitado));
        if (resultado is null) Mensagem = Textos.Ler("FilaOutraOperacao");
        else if (!resultado.EhOk && resultado.Erro != Erro.Cancelado) await _dialogos.MostrarErroAsync(resultado.Erro);
        Sincronizar();
    }

    public void PararApos() => _coordenador.PararApos();

    public void ResolverAqui()
    {
        if (PausadoEm is { } passo) PediuResolverAqui?.Invoke(passo.Item.Caminho);
    }

    public async Task JaResolviAsync()
    {
        var (resultado, texto) = await _controle.RetomarAsync();
        if (resultado == Retomada.Marcadores && await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("FilaMarcadores"), Textos.Formatar("FilaContinuarMesmoAssim", texto), [])))
            (resultado, texto) = await _controle.RetomarAsync(ignorarMarcadores: true);

        Mensagem = texto;
        if (resultado == Retomada.Pronto) await IniciarAsync();
    }

    public async Task PularAsync()
    {
        Mensagem = await _controle.PularAsync() ?? "";
        if (Mensagem.Length == 0) await IniciarAsync();
    }

    public async Task TentarDeNovoAsync()
    {
        if (PausadoEm is not { } passo) return;
        if (passo.Estado == EstadoDoItem.Conflito && !await _dialogos.ConfirmarAsync(new Previa(
                Textos.Ler("FilaRecomecarCommitTitulo"), Textos.Ler("FilaRecomecarCommitConfirmar"), [passo.Titulo]) { Destrutiva = true })) return;
        if (!ReferenceEquals(_servico.Fila.ItemAtual, passo.Item) || _servico.Fila.Estado != EstadoDaFila.Pausada) return;
        Mensagem = await _controle.TentarDeNovoAsync() ?? "";
        if (Mensagem.Length == 0) await IniciarAsync();
    }

    public async Task AbortarAsync()
    {
        var detalhe = VoltarAoAbortar ? Textos.Ler("FilaAbortarComRollback") : Textos.Ler("FilaAbortarSemRollback");
        if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("FilaAbortarTitulo"), Textos.Ler("FilaAbortarDescricao"), [detalhe]) { Destrutiva = true })) return;
        var relatorio = await _controle.AbortarAsync(VoltarAoAbortar);
        var titulo = _servico.Fila.Estado == EstadoDaFila.Abortada ? Textos.Ler("FilaAbortadaTitulo") : Textos.Ler("FilaContinuaPausada");
        await _dialogos.InformarAsync(titulo, string.Join("\n", relatorio));
        Sincronizar();
    }

    public void Remover(PassoDaFila? passo)
    {
        if (passo is not null) _servico.Remover(passo.Item);
    }

    public void Mover(PassoDaFila? passo, int direcao)
    {
        if (passo is not null && _servico.Mover(passo.Item, direcao)) Selecionado = passo;
    }

    public void Limpar() => _servico.Limpar();

    partial void OnDestinoChanged(string value) => Configurar();

    partial void OnBackupChanged(bool value) => Configurar();

    partial void OnAtualizarDestinoChanged(bool value) => Configurar();

    void Configurar()
    {
        if (!_carregando) _servico.Configurar(Destino, Backup, AtualizarDestino);
        OnPropertyChanged(nameof(PodeIniciar));
    }

    void AoMudar() => System.Windows.Application.Current.Dispatcher.InvokeAsync(Sincronizar, DispatcherPriority.Background);

    void Sincronizar()
    {
        var fila = _servico.Fila;
        _carregando = true;
        (Destino, Backup, AtualizarDestino) = (fila.Destino, fila.Backup, fila.AtualizarDestino);
        _carregando = false;
        SincronizarPassos(fila);
        (Total, Aplicados, Pulados, Pendentes) = (fila.Itens.Count, fila.Aplicados, fila.Pulados, fila.Pendentes);
        Progresso = Total == 0 ? 0 : 100.0 * (Aplicados + Pulados) / Total;
        Rodando = fila.Estado == EstadoDaFila.Rodando || _coordenador.EmAndamento;
        PausadoEm = fila.Estado == EstadoDaFila.Pausada ? Passos.FirstOrDefault(p => p.Estado is EstadoDoItem.Conflito or EstadoDoItem.Erro) : null;
        TextoDoEstado = Descrever(fila);
        foreach (var nome in new[] { nameof(Pausada), nameof(PodeEditar), nameof(PodeIniciar), nameof(PodeLimpar), nameof(EhErro), nameof(ListaDeArquivos) })
            OnPropertyChanged(nome);
    }

    // Mesma lista: só atualiza os passos (a animação do estado dispara); lista diferente: refaz.
    void SincronizarPassos(FilaDeCherryPick fila)
    {
        var igual = Passos.Count == fila.Itens.Count && Passos.Zip(fila.Itens).All(par => ReferenceEquals(par.First.Item, par.Second));
        if (igual)
        {
            foreach (var passo in Passos) passo.Atualizar();
            return;
        }

        var antes = Selecionado?.Item;
        Passos.Clear();
        foreach (var item in fila.Itens) Passos.Add(new PassoDaFila(item));
        Selecionado = Passos.FirstOrDefault(p => ReferenceEquals(p.Item, antes));
    }

    static string Descrever(FilaDeCherryPick fila) => fila.Estado switch
    {
        EstadoDaFila.Montando => fila.Itens.Count == 0 ? Textos.Ler("FilaVazia") : Textos.Ler("FilaPronta"),
        EstadoDaFila.Rodando => Textos.Ler("FilaRodando"),
        EstadoDaFila.Pausada => Textos.Ler("FilaPausadaResolva"),
        EstadoDaFila.Parada => Textos.Ler("FilaParada"),
        EstadoDaFila.Concluida => Textos.Ler("FilaConcluida"),
        _ => Textos.Ler("FilaAbortada"),
    };

    async Task CarregarSugestoesAsync()
    {
        var projetos = _servico.Fila.Itens.GroupBy(i => i.Caminho).Select(g => g.First().ComoProjeto()).ToList();
        if (projetos.Count == 0) return;
        var nomes = await _sugestoes.BasesAsync(projetos);
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            foreach (var n in nomes) Sugestoes.Add(n);
        });
    }
}
