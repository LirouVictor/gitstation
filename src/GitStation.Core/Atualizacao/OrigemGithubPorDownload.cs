using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace GitStation.Core.Atualizacao;

/// <summary>
/// Feed de um repositório público do GitHub lido pelos links de download, sem a API REST. O <see cref="GithubSource"/>
/// depende da listagem <c>/repos/{repo}/releases</c>, que já omitiu releases novas (0.2.18 e 0.2.19), e da cota de
/// 60 consultas por hora por IP sem login. O índice vem da release marcada como Latest; cada pacote é baixado da
/// release da própria versão (tag <c>v{versão}</c>, como exige o release.yml), para não depender de qual release
/// for a Latest no momento do download.
/// </summary>
public sealed class OrigemGithubPorDownload(string donoERepo, IFileDownloader? baixador = null) : IUpdateSource
{
    readonly string _base = $"https://github.com/{donoERepo.Trim('/')}/releases";

    public Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null,
        VelopackAsset? latestLocalRelease = null) =>
        new SimpleWebSource($"{_base}/latest/download/", baixador).GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);

    public Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress,
        CancellationToken cancelToken = default)
    {
        ArgumentNullException.ThrowIfNull(releaseEntry);
        return new SimpleWebSource($"{_base}/download/v{releaseEntry.Version}/", baixador)
            .DownloadReleaseEntry(logger, releaseEntry, localFile, progress, cancelToken);
    }
}
