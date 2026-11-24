using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Menage.App.Modulos.JanelaPrincipal;
using Menage.Core;
using Menage.App.Tema;
using Menage.Core.Configuracoes;
using Menage.Core.Protecao;
using Menage.Core.Repos;

namespace Menage.App.Modulos.Configuracoes;

public sealed record OpcaoDeLista(string Id, string Nome);

/// <summary>
/// Janela Configurações: uma tela só, várias seções, um botão Salvar. A tela só edita cópias e entrega tudo aos serviços do
/// Core (que validam e gravam); nada de regra de configuração mora aqui.
/// </summary>
public sealed partial class ConfiguracoesViewModel : ObservableObject
{
    public static readonly IReadOnlyList<string> Secoes =
        ["Git", "Caminhos", "Proteção de branches", "Comportamento"];

    readonly ServicoDeConfiguracoes _configuracoes;
    readonly ProtecaoDeBranches _protecao;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly IServicoDeTema _temaServico;
    readonly InformacoesDoAmbiente _ambiente;

    public ConfiguracoesViewModel(ServicoDeConfiguracoes configuracoes, ProtecaoDeBranches protecao,
        PreferenciasDaJanelaServico preferencias, IServicoDeTema tema, ICatalogoDeTemas temas, InformacoesDoAmbiente ambiente)
    {
        (_configuracoes, _protecao, _preferencias, _temaServico, _ambiente) = (configuracoes, protecao, preferencias, tema, ambiente);
        Temas = temas.Todos.Select(t => new OpcaoDeLista(t.Id, t.Nome)).ToList();
        Diffs = FerramentasDeDiff.Todas.Select(d => new OpcaoDeLista(d, FerramentasDeDiff.Nome(d))).ToList();
        Carregar();
        _ = CarregarAmbienteAsync();
    }

    public IReadOnlyList<OpcaoDeLista> Temas { get; }

    public IReadOnlyList<OpcaoDeLista> Diffs { get; }

    // ---- Git
    [ObservableProperty]
    OpcaoDeLista? _diff;

    [ObservableProperty]
    bool _fetchAutomatico;

    [ObservableProperty]
    string _fetchMinutos = "10";

    [ObservableProperty]
    bool _fetchComTags;

    [ObservableProperty]
    string _versaoDoGit = "git: verificando...";

    [ObservableProperty]
    string _modoSsh = "";

    [ObservableProperty]
    string _winMerge = "";

    [ObservableProperty]
    string _tortoiseGit = "";

    // ---- Proteção
    [ObservableProperty]
    bool _bloquearPush;

    [ObservableProperty]
    bool _bloquearExclusao;

    [ObservableProperty]
    string _branchesProtegidas = "";

    [ObservableProperty]
    bool _validarCommit;

    [ObservableProperty]
    bool _aceitarTicket;

    [ObservableProperty]
    string _tiposDeCommit = "";

    [ObservableProperty]
    bool _saidaRecolhida;

    [ObservableProperty]
    OpcaoDeLista? _tema;

    // ---- Estado da tela
    [ObservableProperty]
    string _mensagem = "";

    [ObservableProperty]
    bool _mensagemEhErro;

    partial void OnTemaChanged(OpcaoDeLista? value)
    {
        if (value is not null && value.Id != _temaServico.Atual.Id) _temaServico.Trocar(value.Id);
    }

    [RelayCommand]
    void RestaurarProtecao()
    {
        BloquearPush = BloquearExclusao = AceitarTicket = true;
        BranchesProtegidas = string.Join(Environment.NewLine, ConfigDeProtecao.BranchesPadrao);
        TiposDeCommit = string.Join(", ", ConfigDeProtecao.TiposPadrao);
        ValidarCommit = false;
        Avisar("Proteção com os valores padrão. Salve para valer.");
    }

    [RelayCommand]
    void Descartar()
    {
        Carregar();
        Avisar("Alterações descartadas.");
    }

    [RelayCommand]
    void Salvar()
    {
        if (!int.TryParse(FetchMinutos.Trim(), out var minutos)) { Avisar("O intervalo do fetch deve ser um número de minutos (1 a 240).", true); return; }
        var geral = MontarGerais(minutos);
        var protecao = MontarProtecao();
        if (geral.Validar() is { } invalida) { Avisar(invalida.ToString(), true); return; }
        if (ValidarCommit && protecao.Tipos.Count == 0) { Avisar("Informe ao menos um tipo de commit (feat, fix...).", true); return; }

        var falhas = new List<string>();
        void Aplicar(string quem, Resultado<Nada> r) { if (!r.EhOk) falhas.Add($"{quem}: {r.Erro}"); }
        Aplicar("Configurações", _configuracoes.Salvar(geral));
        Aplicar("Proteção de branches", _protecao.Salvar(protecao));
        _preferencias.Alterar(p => p with { FetchAutomatico = FetchAutomatico, SaidaRecolhida = SaidaRecolhida });

        if (falhas.Count == 0) Avisar("Configurações salvas.");
        else Avisar(string.Join(" | ", falhas), true);
    }

    ConfiguracoesGerais MontarGerais(int minutos) => _configuracoes.Atual with
    {
        Git = new ConfigDeGit { FerramentaDeDiff = Diff?.Id ?? FerramentasDeDiff.Interno, FetchMinutos = minutos, FetchComTags = FetchComTags },
    };

    ConfigDeProtecao MontarProtecao() => new()
    {
        BloquearPush = BloquearPush,
        BloquearExclusao = BloquearExclusao,
        Branches = Separar(BranchesProtegidas, '\n', ','),
        ValidarCommit = ValidarCommit,
        AceitarTicket = AceitarTicket,
        Tipos = Separar(TiposDeCommit, ',', '\n'),
    };

    static List<string> Separar(string texto, params char[] separadores) =>
        texto.Replace("\r", "").Split(separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    void Carregar()
    {
        var c = _configuracoes.Atual;
        Diff = Diffs.FirstOrDefault(d => d.Id == c.Git.FerramentaDeDiff) ?? Diffs[0];
        FetchAutomatico = _preferencias.Valor.FetchAutomatico;
        FetchMinutos = c.Git.FetchMinutos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        FetchComTags = c.Git.FetchComTags;
        WinMerge = c.Caminhos.WinMerge;
        TortoiseGit = c.Caminhos.TortoiseGit;
        var p = _protecao.Atual;
        (BloquearPush, BloquearExclusao, ValidarCommit, AceitarTicket) = (p.BloquearPush, p.BloquearExclusao, p.ValidarCommit, p.AceitarTicket);
        BranchesProtegidas = string.Join(Environment.NewLine, p.Branches);
        TiposDeCommit = string.Join(", ", p.Tipos);
        SaidaRecolhida = _preferencias.Valor.SaidaRecolhida;
        Tema = Temas.FirstOrDefault(t => t.Id == _temaServico.Atual.Id);
    }

    async Task CarregarAmbienteAsync()
    {
        VersaoDoGit = await _ambiente.VersaoDoGitAsync();
        ModoSsh = await _ambiente.ModoSshAsync();
    }

    void Avisar(string texto, bool erro = false)
    {
        Mensagem = texto;
        MensagemEhErro = erro;
    }
}
