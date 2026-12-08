using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using GitStation.App.Localizacao;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core;
using GitStation.Core.Atualizacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.Instalacoes;

/// <summary>Painel de repouso da tela (a transição troca por <see cref="PainelDeProgresso"/> durante o download).</summary>
public sealed class PainelDeRepouso;

public sealed partial class PainelDeProgresso : ObservableObject
{
    [ObservableProperty] int _percentual;
    [ObservableProperty] string _texto = "";
}

public sealed record LinhaDoHistoricoDeVersoes(NotasDaVersao Entrada, bool EhAtual, bool EhMaisNova)
{
    public string DataFormatada => Entrada.Data?.ToString("d", CultureInfo.CurrentCulture) ?? "";

    public bool SemNotas => Entrada.Secoes.Count == 0;
}

/// <summary>Tela Sobre / Atualizações. Só liga o <see cref="ServicoDeInstalacoes"/> à tela; as regras moram no Core.</summary>
public sealed partial class SobreViewModel : ObservableObject
{
    readonly ServicoDeInstalacoes _servico;
    readonly CoordenadorDeOperacoes? _operacoes;
    readonly Inicializacao.IReinicioDoApp? _reinicio;
    readonly PainelDeRepouso _repouso = new();
    string? _alvo;
    string? _versaoAnterior;
    bool _recarregando;
    bool _fechandoParaInstalar;
    string? _versaoBloqueada;

    public SobreViewModel(ServicoDeInstalacoes servico, ModoDeInicio? modo = null, CoordenadorDeOperacoes? operacoes = null,
        Inicializacao.IReinicioDoApp? reinicio = null)
    {
        _servico = servico;
        _operacoes = operacoes;
        _reinicio = reinicio;
        GitStation = modo is not null;
        _painel = _repouso;
        Recarregar();
        AtualizarHistorico([]);
    }

    public ObservableCollection<VersaoDoFeed> Versoes { get; } = [];

    public PainelDeProgresso Progresso { get; } = new();
    public bool GitStation { get; }
    public bool ExibirOpcoesDeOrigem => !GitStation;

    [ObservableProperty] object _painel;
    [ObservableProperty] int _indicePainel;
    [ObservableProperty] string _versaoAtual = "";
    [ObservableProperty] string _modo = "";
    [ObservableProperty] string _origem = "";
    [ObservableProperty] string _avisoDeOrigem = "";
    [ObservableProperty] bool _canalBeta;
    [ObservableProperty] string _status = Textos.Ler("AtualizacaoNaoVerificada");
    [ObservableProperty] string _notas = "";
    [ObservableProperty] VersaoDoFeed? _selecionada;
    [ObservableProperty] IReadOnlyList<LinhaDoHistoricoDeVersoes> _historico = [];
    [ObservableProperty] LinhaDoHistoricoDeVersoes? _selecionadaNoHistorico;
    [ObservableProperty] bool _ocupado;
    [ObservableProperty] bool _confirmando;
    [ObservableProperty] string _textoDaConfirmacao = "";
    [ObservableProperty] string _erro = "";
    [ObservableProperty] bool _podeInstalarMesmoAssim;

    /// <summary>
    /// A janela que mostra o progresso não fecha no meio do download. Quando o próprio atualizador pede para fechar as
    /// janelas antes de instalar, ela não pode vetar: senão a atualização se bloqueia sozinha.
    /// </summary>
    public bool PermiteFechar => IndicePainel != 1 || _fechandoParaInstalar;

    public bool VerificarAutomaticamente
    {
        get => _servico.VerificarAutomaticamente;
        set
        {
            if (value == VerificarAutomaticamente) return;
            try { _servico.DefinirVerificacaoAutomatica(value); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Erro = Textos.Formatar("AtualizacaoErroPreferencia", ex.Message);
            }
            OnPropertyChanged();
        }
    }

    public bool PodeVerificar => !Ocupado;

    public bool PodeAtualizar => !Ocupado && _alvo is not null;

    public bool PodeVoltar => !Ocupado && _versaoAnterior is not null;

    public string TextoAtualizar => _alvo is null ? Textos.Ler("Atualizar") : Textos.Formatar("AtualizacaoParaVersao", _alvo);

    public string TextoVoltar => _versaoAnterior is null ? Textos.Ler("AtualizacaoVoltarAnterior") : Textos.Formatar("AtualizacaoVoltarVersao", _versaoAnterior);

    partial void OnOcupadoChanged(bool value) => AtualizarBotoes();

    partial void OnSelecionadaChanged(VersaoDoFeed? value) => Notas = value?.Notas ?? Textos.Ler("AtualizacaoSemNotas");

    partial void OnCanalBetaChanged(bool value)
    {
        if (_recarregando) return;
        _servico.DefinirCanal(value ? CanalDeAtualizacao.Beta : CanalDeAtualizacao.Estavel);
        VerificarAsync().SemEsperar();
    }

    void Recarregar()
    {
        _recarregando = true;
        var s = _servico.Situacao;
        VersaoAtual = s.VersaoAtual;
        Modo = s.Instalado ? Textos.Ler("AtualizacaoModoInstalado") : Textos.Ler("AtualizacaoModoPortatil");
        Origem = s.Origem ?? "";
        AvisoDeOrigem = s.OrigemDoAmbiente is { } e ? Textos.Formatar("AtualizacaoOrigemAmbiente", e) : "";
        CanalBeta = s.Canal == CanalDeAtualizacao.Beta;
        _recarregando = false;
    }

    [RelayCommand]
    public async Task VerificarAsync()
    {
        if (Ocupado) return;
        Ocupado = true;
        Erro = "";
        try
        {
            var r = await _servico.VerificarAsync();
            Status = r.Estado switch
            {
                EstadoDaVerificacao.SemOrigem => Textos.Ler("AtualizacaoSemOrigem"),
                EstadoDaVerificacao.ForaDoInstalador => Textos.Ler("AtualizacaoForaInstalador"),
                EstadoDaVerificacao.EmDia => Textos.Ler("AtualizacaoEmDia"),
                EstadoDaVerificacao.NovaVersao => Textos.Formatar("AtualizacaoNovaVersao", r.Versao),
                _ => Textos.Ler("AtualizacaoFalhou"),
            };
            if (r.Estado == EstadoDaVerificacao.Falhou) Erro = r.Mensagem ?? "";
            _alvo = r.Estado == EstadoDaVerificacao.NovaVersao ? r.Versao : null;
            await CarregarListaAsync();
        }
        finally
        {
            Ocupado = false;
            AtualizarBotoes();
        }
    }

    async Task CarregarListaAsync()
    {
        Versoes.Clear();
        _versaoAnterior = null;
        var lista = await _servico.ListarAsync();
        if (!lista.EhOk)
        {
            Notas = "";
            return;
        }

        foreach (var v in lista.Valor) Versoes.Add(v);
        _versaoAnterior = _servico.VersaoAnterior(lista.Valor);
        Selecionada = lista.Valor.Count == 0 ? null : lista.Valor.FirstOrDefault(v => v.EhAtual) ?? lista.Valor[0];
        AtualizarHistorico(lista.Valor);
    }

    void AtualizarHistorico(IReadOnlyList<VersaoDoFeed> disponiveis)
    {
        if (!GitStation) return;
        var selecionada = SelecionadaNoHistorico?.Entrada.Versao;
        var maisNova = disponiveis.FirstOrDefault(v => v.EhMaisNova)?.Versao;
        var notas = HistoricoDeVersoes.Incorporado.ToDictionary(v => v.Versao, StringComparer.Ordinal);
        notas.TryAdd(VersaoAtual, new(VersaoAtual, null, []));
        foreach (var v in disponiveis)
            if (!notas.TryGetValue(v.Versao, out var entrada) || entrada.Secoes.Count == 0)
                notas[v.Versao] = HistoricoDeVersoes.DoFeed(v.Versao, v.Notas);

        Historico = [.. notas.Values.OrderByDescending(v => v.Versao, VersaoSemantica.Comparador)
            .Select(v => new LinhaDoHistoricoDeVersoes(v, v.Versao == VersaoAtual, v.Versao == maisNova))];
        SelecionadaNoHistorico = Historico.FirstOrDefault(v => v.Entrada.Versao == selecionada)
            ?? Historico.FirstOrDefault(v => v.EhAtual) ?? Historico[0];
    }

    [RelayCommand]
    void SalvarOrigem()
    {
        _servico.DefinirOrigem(Origem);
        Recarregar();
        VerificarAsync().SemEsperar();
    }

    [RelayCommand]
    async Task AtualizarAsync()
    {
        if (_alvo is not null) await InstalarAsync(_alvo);
    }

    public Task InstalarVersaoAsync(string versao)
    {
        if (Ocupado) return Task.CompletedTask;
        _alvo = versao;
        Status = Textos.Formatar("AtualizacaoNovaVersao", versao);
        AtualizarBotoes();
        return InstalarAsync(versao);
    }

    /// <summary>Voltar pede confirmação na própria tela (um clique a mais), porque reinicia o app.</summary>
    [RelayCommand]
    void PedirVoltar()
    {
        if (_versaoAnterior is null) return;
        TextoDaConfirmacao = Textos.Formatar("AtualizacaoConfirmarVolta", VersaoAtual, _versaoAnterior);
        Confirmando = true;
    }

    [RelayCommand]
    void CancelarVoltar() => Confirmando = false;

    [RelayCommand]
    async Task ConfirmarVoltarAsync()
    {
        Confirmando = false;
        if (_versaoAnterior is not null) await InstalarAsync(_versaoAnterior);
    }

    /// <summary>Saída para quando uma janela não fechou: instala assim mesmo, e o que estiver aberto nela se perde.</summary>
    [RelayCommand]
    Task InstalarMesmoAssimAsync() => _versaoBloqueada is { } versao ? InstalarAsync(versao, forcar: true) : Task.CompletedTask;

    async Task InstalarAsync(string versao, bool forcar = false)
    {
        if (Ocupado) return;
        if (_operacoes?.EmAndamento == true)
        {
            Erro = Textos.Ler("AtualizacaoAguardarGit");
            return;
        }
        Ocupado = true;
        Erro = "";
        (PodeInstalarMesmoAssim, _versaoBloqueada) = (false, null);
        Progresso.Percentual = 0;
        Progresso.Texto = Textos.Formatar("AtualizacaoBaixando", versao);
        (Painel, IndicePainel) = (Progresso, 1);
        var progresso = new Progress<int>(p => (Progresso.Percentual, Progresso.Texto) = (p, p >= 100
            ? Textos.Formatar("AtualizacaoInstalando", versao)
            : Textos.Formatar("AtualizacaoBaixandoProgresso", versao, p)));
        var r = await _servico.InstalarAsync(versao, progresso, antesDeReiniciar: () => AntesDeReiniciarAsync(versao, forcar));
        if (!r.EhOk) Erro = r.Erro.ToString();
        (Painel, IndicePainel) = (_repouso, 0);
        Ocupado = false;
    }

    /// <summary>
    /// O app fecha sem passar pelas janelas ao aplicar a atualização: elas fecham antes, pelo caminho normal, para que
    /// diff, conflito e Configurações perguntem sobre o que não foi salvo. Se alguma não fechar, a tela diz qual e
    /// oferece instalar mesmo assim: a checagem nunca prende o usuário numa versão.
    /// </summary>
    async Task<Erro?> AntesDeReiniciarAsync(string versao, bool forcar)
    {
        if (_operacoes?.EmAndamento == true) return new Erro(Textos.Ler("AtualizacaoAguardarGit"));
        if (forcar || _reinicio is null) return null;
        _fechandoParaInstalar = true;
        try
        {
            if (await _reinicio.JanelaQueFicouAbertaAsync() is not { } aberta) return null;
            (PodeInstalarMesmoAssim, _versaoBloqueada) = (true, versao);
            var causa = string.IsNullOrWhiteSpace(aberta)
                ? Textos.Ler("AtualizacaoJanelaAberta")
                : Textos.Formatar("AtualizacaoJanelaAbertaNomeada", aberta);
            return new Erro(causa, null, Textos.Ler("AtualizacaoSalveEInstale"));
        }
        finally { _fechandoParaInstalar = false; }
    }

    void AtualizarBotoes()
    {
        OnPropertyChanged(nameof(PodeVerificar));
        OnPropertyChanged(nameof(PodeAtualizar));
        OnPropertyChanged(nameof(PodeVoltar));
        OnPropertyChanged(nameof(TextoAtualizar));
        OnPropertyChanged(nameof(TextoVoltar));
    }
}
