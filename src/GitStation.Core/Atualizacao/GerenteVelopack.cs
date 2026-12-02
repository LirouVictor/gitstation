using Velopack;
using Velopack.Sources;

namespace GitStation.Core.Atualizacao;

/// <summary>
/// Origem: pasta local/UNC, URL http(s) ou "github:dono/repo" (token só pela variável de ambiente). GitHub sem token
/// usa os links de download (<see cref="OrigemGithubPorDownload"/>), não a API.
/// </summary>
public static class FabricaDeOrigem
{
    const string PrefixoGithub = "github:";

    public static IUpdateSource Criar(string origem)
        => Criar(origem, Environment.GetEnvironmentVariable(OpcoesDeAtualizacao.VariavelToken), considerarPreReleases: false);

    public static IUpdateSource Criar(string origem, string? token, bool considerarPreReleases)
    {
        if (!origem.StartsWith(PrefixoGithub, StringComparison.OrdinalIgnoreCase))
            return origem.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? new SimpleWebSource(origem)
                : new SimpleFileSource(new DirectoryInfo(origem));

        // Sem token e sem pre-releases, os links de download bastam; a API só fica para repositório privado ou canal com pre-releases.
        var repositorio = origem[PrefixoGithub.Length..];
        return string.IsNullOrWhiteSpace(token) && !considerarPreReleases
            ? new OrigemGithubPorDownload(repositorio)
            : new GithubSource($"https://github.com/{repositorio}", token, considerarPreReleases);
    }
}

/// <summary>Implementação real sobre o <see cref="UpdateManager"/>. Voltar de versão = baixar o pacote completo mais antigo do feed.</summary>
public sealed class GerenteVelopack : IGerenteDeInstalacao
{
    readonly Expondo _gerente;
    readonly IUpdateSource _origem;
    readonly Dictionary<string, VelopackAsset> _completos = [];

    public GerenteVelopack(string origem, string? canal)
        : this(FabricaDeOrigem.Criar(origem), canal)
    {
    }

    public GerenteVelopack(IUpdateSource origem, string? canal)
    {
        _origem = origem;
        _gerente = new Expondo(_origem, OpcoesDoCanal(canal));
    }

    /// <summary>Canal estável é o padrão do pacote; "beta" é publicado com <c>vpk pack --channel beta</c>.</summary>
    public static UpdateOptions OpcoesDoCanal(string? canal) =>
        new() { ExplicitChannel = string.IsNullOrWhiteSpace(canal) ? null : canal, AllowVersionDowngrade = true };

    public bool Instalado => _gerente.IsInstalled;

    public string? VersaoAtual => _gerente.IsInstalled ? _gerente.CurrentVersion?.ToString() : null;

    public async Task<IReadOnlyList<LancamentoDaVersao>> ListarAsync(CancellationToken ct = default)
    {
        if (!Instalado) return [];
        var feed = await _origem.GetReleaseFeed(_gerente.Registro, _gerente.AppId!, _gerente.CanalEfetivo, null, null!).WaitAsync(ct);
        _completos.Clear();
        foreach (var a in feed.Assets.Where(a => a.Type == VelopackAssetType.Full)) _completos[a.Version.ToString()!] = a!;
        return _completos.Values.Select(a => new LancamentoDaVersao(a.Version.ToString(), a.NotesMarkdown, a.Size)).ToList();
    }

    public Task BaixarAsync(string versao, IProgress<int> progresso, CancellationToken ct = default) =>
        _gerente.DownloadUpdatesAsync(Informacao(versao), progresso.Report, ct);

    /// <summary>
    /// Aplica em silêncio e reabre o app. O ApplyUpdatesAndRestart mostrava a janela nativa do Velopack ("Instalando
    /// Atualização", estilo Windows); o aviso agora é o do próprio GitStation, antes de fechar.
    /// </summary>
    public void AplicarEReiniciar(string versao)
    {
        _gerente.WaitExitThenApplyUpdates(Informacao(versao).TargetFullRelease, silent: true, restart: true, []);
        Environment.Exit(0);
    }

    UpdateInfo Informacao(string versao)
    {
        if (!_completos.TryGetValue(versao, out var alvo)) throw new InvalidOperationException($"A versão {versao} não está no feed carregado.");
        var recuo = alvo.Version < _gerente.CurrentVersion;
        return new UpdateInfo(alvo, recuo, null!, []);
    }
}

public sealed class FabricaDeGerenteVelopack(Func<string, IUpdateSource>? criarOrigem = null) : IFabricaDeGerente
{
    public IGerenteDeInstalacao? Criar(string? origem, string? canal) =>
        string.IsNullOrWhiteSpace(origem) ? null : new GerenteVelopack((criarOrigem ?? FabricaDeOrigem.Criar)(origem), canal);
}

/// <summary>Abre os membros protegidos do <see cref="UpdateManager"/> que a leitura do feed precisa.</summary>
sealed class Expondo(IUpdateSource origem, UpdateOptions opcoes) : UpdateManager(origem, opcoes)
{
    public Velopack.Logging.IVelopackLogger Registro => Log;

    public string CanalEfetivo => Channel ?? DefaultChannel;
}
