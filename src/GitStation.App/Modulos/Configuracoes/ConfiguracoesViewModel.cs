using GitStation.App.Localizacao;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;
using GitStation.Core.Protecao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.Configuracoes;

public sealed record OpcaoDeLista(string Id, string Nome);

/// <summary>
/// Janela Configurações: uma tela só, várias seções, um botão Salvar. A tela só edita cópias e entrega tudo aos serviços do
/// Core (que validam e gravam); nada de regra de configuração mora aqui.
/// </summary>
public sealed partial class ConfiguracoesViewModel : ObservableObject
{
    public static readonly IReadOnlyList<string> Secoes =
        ["git", "caminhos", "protecao", "aparencia", "atalhos", "icones", "projetos", "grupos", "atualizacoes", "ssh", "checkout", "transferencia"];

    readonly ServicoDeConfiguracoes _configuracoes;
    readonly ProtecaoDeBranches _protecao;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly InformacoesDoAmbiente _ambiente;
    readonly IGit _git;
    readonly IConfiguracaoDeProjetos _projetos;

    public ConfiguracoesViewModel(ServicoDeConfiguracoes configuracoes, ProtecaoDeBranches protecao,
        PreferenciasDaJanelaServico preferencias, InformacoesDoAmbiente ambiente, IGit git, IConfiguracaoDeProjetos projetos,
        Personalizacao.PersonalizacaoViewModel aparencia)
    {
        Aparencia = aparencia;
        (_configuracoes, _protecao, _preferencias, _ambiente) = (configuracoes, protecao, preferencias, ambiente);
        _git = git;
        _projetos = projetos;
        Diffs = [new(FerramentasDeDiff.Interno, FerramentasDeDiff.Nome(FerramentasDeDiff.Interno)),
            new(FerramentasDeDiff.Personalizada, FerramentasDeDiff.Nome(FerramentasDeDiff.Personalizada))];
        Carregar();
        ObservarAlteracoesManuais();
        CarregarAmbienteAsync().SemEsperar();
    }

    public IReadOnlyList<OpcaoDeLista> Diffs { get; }

    /// <summary>Preferências de aparência e atalhos que são gravadas ao editar.</summary>
    public Personalizacao.PersonalizacaoViewModel Aparencia { get; }

    public void AtualizarDestinosDeCheckout() => Checkout.AtualizarDestinos(DestinosDeCheckout());

    IReadOnlyList<DestinoDeCheckout> DestinosDeCheckout() =>
    [
        .. _projetos.Catalogo.Grupos.Select(g => new DestinoDeCheckout(g.Id, Textos.Formatar("ConfigDestinoGrupo", g.Nome), false)),
        .. _projetos.Projetos.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase)
            .Select(p => new DestinoDeCheckout(p.Caminho, Textos.Formatar("ConfigDestinoProjeto", p.Nome, p.Caminho), true)),
    ];

    /// <summary>Seção "Regras de checkout": várias regras, cada uma com suas origens e seu destino.</summary>
    public RegrasDeCheckoutViewModel Checkout { get; } = new();

    public IReadOnlyList<OpcaoDeLista> ClientesSsh { get; } =
    [
        new(nameof(ClienteSsh.DoGit), Textos.Ler("SshConfiguracaoGit")),
        new(nameof(ClienteSsh.OpenSsh), "OpenSSH"),
        new(nameof(ClienteSsh.Plink), "Plink (PuTTY / Pageant)"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsaPlink), nameof(AjudaDoClienteSsh))]
    OpcaoDeLista? _sshSelecionado;

    public bool UsaPlink => SshSelecionado?.Id == nameof(ClienteSsh.Plink);

    public string AjudaDoClienteSsh => SshSelecionado?.Id switch
    {
        nameof(ClienteSsh.Plink) => Textos.Ler("SshAjudaPlink"),
        nameof(ClienteSsh.OpenSsh) => Textos.Ler("SshAjudaOpenSsh"),
        _ => Textos.Ler("SshAjudaConfiguracaoGit"),
    };

    [ObservableProperty]
    string _executavelPlink = "";

    [ObservableProperty]
    string _chavePpk = "";

    [ObservableProperty]
    string _remotoSsh = "";

    [RelayCommand]
    async Task TestarRemotoSshAsync()
    {
        var url = RemotoSsh.Trim();
        var temFormatoSsh = url.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)
            || System.Text.RegularExpressions.Regex.IsMatch(url, @"^[\w.-]+@[\w.-]+:.+$");
        if (!temFormatoSsh)
        {
            Avisar(Textos.Ler("SshInformeUrl"), true);
            return;
        }

        if (MontarSsh() != _configuracoes.Atual.Ssh)
        {
            Avisar(Textos.Ler("SshSalvarAntesDoTeste"), true);
            return;
        }

        Avisar(Textos.Ler("SshConsultando"));
        var resultado = await _git.ExecutarAsync(Git.Em(System.IO.Path.GetTempPath())
            .Config("protocol.allow", "never").Config("protocol.ssh.allow", "always")
            .Comando("ls-remote").Caminhos([url]).ComTimeout(TimeSpan.FromSeconds(20)));
        if (resultado.EhOk) Avisar(Textos.Ler("SshConfirmado"));
        else Avisar(resultado.Erro.ToString(), true);
    }

    ConfigDeSsh MontarSsh() => new()
    {
        Cliente = Enum.TryParse<ClienteSsh>(SshSelecionado?.Id, out var cliente) ? cliente : ClienteSsh.DoGit,
        ExecutavelPlink = ExecutavelPlink.Trim(),
        ChavePpk = ChavePpk.Trim(),
    };

    // ---- Git
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiffPersonalizado))]
    OpcaoDeLista? _diff;

    public bool DiffPersonalizado => Diff?.Id == FerramentasDeDiff.Personalizada;

    public bool UsaArgumentos => FerramentasExternasDeDiff.Identificar(ExecutavelDiff) == FerramentasDeDiff.Personalizada;

    public string DicaDaFerramenta => UsaArgumentos ? Textos.Ler("DiffDetectar")
        : Textos.Formatar("DiffDetectada", FerramentasDeDiff.Nome(FerramentasExternasDeDiff.Identificar(ExecutavelDiff)));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsaArgumentos), nameof(DicaDaFerramenta))]
    string _executavelDiff = "";

    [ObservableProperty]
    string _argumentosDiff = "";

    [ObservableProperty]
    string _argumentosConflito = "";

    [ObservableProperty]
    bool _fetchAutomatico;

    [ObservableProperty]
    string _fetchMinutos = "10";

    [ObservableProperty]
    bool _fetchComTags;

    [ObservableProperty]
    bool _editorGpuNoNavegador;

    /// <summary>Padrão da pasta de uma worktree nova: {pai}, {repo} e {branch}.</summary>
    [ObservableProperty]
    string _pastaDasWorktrees = "";

    [ObservableProperty]
    string _versaoDoGit = Textos.Ler("ConfigVerificandoGit");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvisoDoEditor), nameof(TemAvisoDoEditor))]
    string _editorDasPastas = "";

    [ObservableProperty]
    string _argumentosDoEditor = Core.Worktrees.EditorDaPasta.PadraoDosArgumentos;

    /// <summary>Aviso embaixo do campo do editor: o executável não existe (salvar recusa), ou qual será usado se vazio.</summary>
    public string AvisoDoEditor => Core.Worktrees.EditorDaPasta.Validar(EditorDasPastas.Trim()) is { } erro ? erro.Causa : "";

    public bool TemAvisoDoEditor => AvisoDoEditor.Length > 0;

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

    // ---- Estado da tela
    [ObservableProperty]
    string _mensagem = "";

    [ObservableProperty]
    bool _mensagemEhErro;

    [RelayCommand]
    void RestaurarProtecao()
    {
        BloquearPush = BloquearExclusao = AceitarTicket = true;
        BranchesProtegidas = string.Join(Environment.NewLine, ConfigDeProtecao.BranchesPadrao);
        TiposDeCommit = string.Join(", ", ConfigDeProtecao.TiposPadrao);
        ValidarCommit = false;
        Avisar(Textos.Ler("ConfigProtecaoPadrao"));
    }

    [RelayCommand(CanExecute = nameof(TemAlteracoesPendentes))]
    void Descartar()
    {
        Carregar();
        Avisar(Textos.Ler("ConfigAlteracoesDescartadas"));
    }

    [RelayCommand(CanExecute = nameof(TemAlteracoesPendentes))]
    void Salvar()
    {
        if (!int.TryParse(FetchMinutos.Trim(), out var minutos)) { Avisar(Textos.Ler("ConfigIntervaloDoFetchInvalido"), true); return; }
        var geral = MontarGerais(minutos);
        var protecao = MontarProtecao();
        if (geral.Validar() is { } invalida) { Avisar(invalida.ToString(), true); return; }
        if (ValidarCommit && protecao.Tipos.Count == 0) { Avisar(Textos.Ler("ConfigInformeTipo"), true); return; }

        var falhas = new List<string>();
        void Aplicar(string quem, Resultado<Nada> r) { if (!r.EhOk) falhas.Add($"{quem}: {r.Erro}"); }
        Aplicar(Textos.Ler("Configuracoes"), _configuracoes.Salvar(geral));
        Aplicar(Textos.Ler("ProtecaoBranches"), _protecao.Salvar(protecao));
        Aplicar(Textos.Ler("JanelaPrincipal"), _preferencias.Alterar(p => p with
            { FetchAutomatico = FetchAutomatico, SaidaRecolhida = SaidaRecolhida }));

        if (falhas.Count == 0)
        {
            _estadoSalvo = EstadoEditado();
            AtualizarEstadoDaGravacao();
            Avisar(Textos.Ler("ConfigSalvas"));
            CarregarAmbienteAsync().SemEsperar();
        }
        else Avisar(string.Join(" | ", falhas), true);
    }

    ConfiguracoesGerais MontarGerais(int minutos) => _configuracoes.Atual with
    {
        Ssh = MontarSsh(),
        RegraDeCheckout = Checkout.Montar(),
        Caminhos = _configuracoes.Atual.Caminhos with
        {
            ExecutavelDiff = ExecutavelDiff.Trim(), ArgumentosDiff = ArgumentosDiff.Trim(), ArgumentosConflito = ArgumentosConflito.Trim(),
            Editor = EditorDasPastas.Trim(),
            ArgumentosDoEditor = ArgumentosDoEditor.Trim().Length > 0 ? ArgumentosDoEditor.Trim() : Core.Worktrees.EditorDaPasta.PadraoDosArgumentos,
        },
        Git = new ConfigDeGit { FerramentaDeDiff = Diff?.Id ?? FerramentasDeDiff.Interno, FetchMinutos = minutos, FetchComTags = FetchComTags,
            EditorGpuNoNavegador = EditorGpuNoNavegador,
            PastaDasWorktrees = PastaDasWorktrees.Trim().Length > 0 ? PastaDasWorktrees.Trim() : Core.Worktrees.CriacaoDeWorktree.PadraoDaPasta },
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

    string _estadoSalvo = "";

    string EstadoEditado() => System.Text.Json.JsonSerializer.Serialize(new
    {
        FetchMinutos, FetchAutomatico, FetchComTags, EditorGpuNoNavegador, PastaDasWorktrees, Diff, ExecutavelDiff, ArgumentosDiff, ArgumentosConflito, SaidaRecolhida, EditorDasPastas, ArgumentosDoEditor,
        Ssh = MontarSsh(), Protecao = MontarProtecao(), Regra = Checkout.Montar(),
    });

    public bool TemAlteracoesPendentes => EstadoEditado() != _estadoSalvo;

    void Carregar()
    {
        var c = _configuracoes.Atual;
        Checkout.Carregar(c.RegraDeCheckout, DestinosDeCheckout());
        Diff = FerramentasDeDiff.Normalizar(c.Git.FerramentaDeDiff) == FerramentasDeDiff.Interno ? Diffs[0] : Diffs[1];
        FetchAutomatico = _preferencias.Valor.FetchAutomatico;
        FetchMinutos = c.Git.FetchMinutos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        FetchComTags = c.Git.FetchComTags;
        EditorGpuNoNavegador = c.Git.EditorGpuNoNavegador;
        PastaDasWorktrees = c.Git.PastaDasWorktrees;
        SshSelecionado = ClientesSsh.FirstOrDefault(o => o.Id == c.Ssh.Cliente.ToString()) ?? ClientesSsh[0];
        ExecutavelPlink = c.Ssh.ExecutavelPlink;
        ChavePpk = c.Ssh.ChavePpk;
        ExecutavelDiff = FerramentasExternasDeDiff.Executavel(c) ?? (c.Git.FerramentaDeDiff switch
        {
            FerramentasDeDiff.WinMerge => c.Caminhos.WinMerge,
            FerramentasDeDiff.Tortoise when c.Caminhos.TortoiseGit.Length > 0 => System.IO.Path.Combine(c.Caminhos.TortoiseGit, "TortoiseGitProc.exe"),
            _ => c.Caminhos.ExecutavelDiff,
        });
        ArgumentosDiff = c.Caminhos.ArgumentosDiff;
        ArgumentosConflito = c.Caminhos.ArgumentosConflito;
        EditorDasPastas = c.Caminhos.Editor;
        ArgumentosDoEditor = c.Caminhos.ArgumentosDoEditor;
        var p = _protecao.Atual;
        (BloquearPush, BloquearExclusao, ValidarCommit, AceitarTicket) = (p.BloquearPush, p.BloquearExclusao, p.ValidarCommit, p.AceitarTicket);
        BranchesProtegidas = string.Join(Environment.NewLine, p.Branches);
        TiposDeCommit = string.Join(", ", p.Tipos);
        SaidaRecolhida = _preferencias.Valor.SaidaRecolhida;
        _estadoSalvo = EstadoEditado();
        AtualizarEstadoDaGravacao();
    }

    async Task CarregarAmbienteAsync()
    {
        VersaoDoGit = (await _ambiente.VersaoDoGitAsync()).Exibicao;
    }

    void Avisar(string texto, bool erro = false)
    {
        Mensagem = texto;
        MensagemEhErro = erro;
    }
}
