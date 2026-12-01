using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Configuracoes;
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
        ["Git", "Caminhos", "Proteção de branches", "Aparência e interface", "Atalhos", "Ícones", "Projetos", "Grupos", "Atualizações", "SSH", "Regras de checkout", "Importar e exportar"];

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
        Diffs = FerramentasDeDiff.Todas.Select(d => new OpcaoDeLista(d, FerramentasDeDiff.Nome(d))).ToList();
        Carregar();
        _ = CarregarAmbienteAsync();
    }

    public IReadOnlyList<OpcaoDeLista> Diffs { get; }

    /// <summary>Seções Aparência e Atalhos: valem na hora; Salvar confirma e Descartar volta ao estado salvo.</summary>
    public Personalizacao.PersonalizacaoViewModel Aparencia { get; }

    public void AtualizarDestinosDeCheckout() => Checkout.AtualizarDestinos(DestinosDeCheckout());

    IReadOnlyList<DestinoDeCheckout> DestinosDeCheckout() =>
    [
        .. _projetos.Catalogo.Grupos.Select(g => new DestinoDeCheckout(g.Id, $"Grupo · {g.Nome}", false)),
        .. _projetos.Projetos.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase)
            .Select(p => new DestinoDeCheckout(p.Caminho, $"Projeto · {p.Nome} ({p.Caminho})", true)),
    ];

    /// <summary>Seção "Regras de checkout": várias regras, cada uma com suas origens e seu destino.</summary>
    public RegrasDeCheckoutViewModel Checkout { get; } = new();

    public IReadOnlyList<OpcaoDeLista> ClientesSsh { get; } =
    [
        new(nameof(ClienteSsh.DoGit), "Configuração do Git"),
        new(nameof(ClienteSsh.OpenSsh), "OpenSSH"),
        new(nameof(ClienteSsh.Plink), "Plink (PuTTY / Pageant)"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsaPlink), nameof(AjudaDoClienteSsh))]
    OpcaoDeLista? _sshSelecionado;

    public bool UsaPlink => SshSelecionado?.Id == nameof(ClienteSsh.Plink);

    public string AjudaDoClienteSsh => SshSelecionado?.Id switch
    {
        nameof(ClienteSsh.Plink) => "Use este modo para reaproveitar a chave .ppk do TortoiseGit. Se necessário, localize o plink.exe do PuTTY.",
        nameof(ClienteSsh.OpenSsh) => "Use este modo para escolher explicitamente o OpenSSH. Carregue a chave privada no ssh-agent ou indique o arquivo em ~/.ssh/config.",
        _ => "Use este modo se o Git já acessa seus repositórios por SSH. O GitStation deixa o próprio Git escolher o cliente e a chave conforme a configuração do repositório, do usuário e do ambiente.",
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
            Avisar("Informe uma URL SSH, por exemplo git@github.com:conta/repositorio.git.", true);
            return;
        }

        if (MontarSsh() != _configuracoes.Atual.Ssh)
        {
            Avisar("Salve a configuração SSH para testá-la.", true);
            return;
        }

        Avisar("Consultando as referências do remoto…");
        var resultado = await _git.ExecutarAsync(Git.Em(System.IO.Path.GetTempPath())
            .Config("protocol.allow", "never").Config("protocol.ssh.allow", "always")
            .Comando("ls-remote").Caminhos([url]).ComTimeout(TimeSpan.FromSeconds(20)));
        if (resultado.EhOk) Avisar("Acesso SSH confirmado.");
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
    OpcaoDeLista? _diff;

    [ObservableProperty]
    bool _fetchAutomatico;

    [ObservableProperty]
    string _fetchMinutos = "10";

    [ObservableProperty]
    bool _fetchComTags;

    [ObservableProperty]
    string _versaoDoGit = "git: verificando…";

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
        Avisar("Proteção com os valores padrão. Salve para valer.");
    }

    [RelayCommand]
    void Descartar()
    {
        Carregar();
        Aparencia.Descartar();
        Avisar("Alterações descartadas.");
    }

    [RelayCommand]
    void Salvar()
    {
        if (!int.TryParse(FetchMinutos.Trim(), out var minutos)) { Avisar("O intervalo do fetch deve ser um número de minutos (1 a 240).", true); return; }
        var geral = MontarGerais(minutos);
        var protecao = MontarProtecao();
        if (geral.Validar() is { } invalida) { Avisar(invalida.ToString(), true); return; }
        if (ValidarCommit && protecao.Tipos.Count == 0) { Avisar("Informe ao menos um tipo de commit (feat, fix…).", true); return; }

        var falhas = new List<string>();
        void Aplicar(string quem, Resultado<Nada> r) { if (!r.EhOk) falhas.Add($"{quem}: {r.Erro}"); }
        Aplicar("Configurações", _configuracoes.Salvar(geral));
        Aplicar("Proteção de branches", _protecao.Salvar(protecao));
        _preferencias.Alterar(p => p with { FetchAutomatico = FetchAutomatico, SaidaRecolhida = SaidaRecolhida });

        if (falhas.Count == 0)
        {
            _estadoSalvo = EstadoEditado();
            Aparencia.MarcarComoSalvo();
            Avisar("Configurações salvas.");
            _ = CarregarAmbienteAsync();
        }
        else Avisar(string.Join(" | ", falhas), true);
    }

    ConfiguracoesGerais MontarGerais(int minutos) => _configuracoes.Atual with
    {
        Ssh = MontarSsh(),
        RegraDeCheckout = Checkout.Montar(),
        Caminhos = _configuracoes.Atual.Caminhos with { WinMerge = WinMerge.Trim(), TortoiseGit = TortoiseGit.Trim() },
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

    string _estadoSalvo = "";

    string EstadoEditado() => System.Text.Json.JsonSerializer.Serialize(new
    {
        FetchMinutos, FetchAutomatico, FetchComTags, Diff, SaidaRecolhida, WinMerge, TortoiseGit,
        Ssh = MontarSsh(), Protecao = MontarProtecao(), Regra = Checkout.Montar(),
    });

    internal bool TemAlteracoesPendentes => EstadoEditado() != _estadoSalvo;

    void Carregar()
    {
        var c = _configuracoes.Atual;
        Checkout.Carregar(c.RegraDeCheckout, DestinosDeCheckout());
        Diff = Diffs.FirstOrDefault(d => d.Id == c.Git.FerramentaDeDiff) ?? Diffs[0];
        FetchAutomatico = _preferencias.Valor.FetchAutomatico;
        FetchMinutos = c.Git.FetchMinutos.ToString(System.Globalization.CultureInfo.InvariantCulture);
        FetchComTags = c.Git.FetchComTags;
        SshSelecionado = ClientesSsh.FirstOrDefault(o => o.Id == c.Ssh.Cliente.ToString()) ?? ClientesSsh[0];
        ExecutavelPlink = c.Ssh.ExecutavelPlink;
        ChavePpk = c.Ssh.ChavePpk;
        WinMerge = c.Caminhos.WinMerge;
        TortoiseGit = c.Caminhos.TortoiseGit;
        var p = _protecao.Atual;
        (BloquearPush, BloquearExclusao, ValidarCommit, AceitarTicket) = (p.BloquearPush, p.BloquearExclusao, p.ValidarCommit, p.AceitarTicket);
        BranchesProtegidas = string.Join(Environment.NewLine, p.Branches);
        TiposDeCommit = string.Join(", ", p.Tipos);
        SaidaRecolhida = _preferencias.Valor.SaidaRecolhida;
        _estadoSalvo = EstadoEditado();
    }

    async Task CarregarAmbienteAsync()
    {
        VersaoDoGit = await _ambiente.VersaoDoGitAsync();
    }

    void Avisar(string texto, bool erro = false)
    {
        Mensagem = texto;
        MensagemEhErro = erro;
    }
}
