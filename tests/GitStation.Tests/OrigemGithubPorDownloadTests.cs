using GitStation.Core.Atualizacao;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace GitStation.Tests;

public class OrigemGithubPorDownloadTests
{
    const string Feed = """{"Assets":[{"PackageId":"GitStationApp","Version":"0.2.19","Type":"Full","FileName":"GitStationApp-0.2.19-full.nupkg","Size":10}]}""";

    [Fact]
    public async Task Le_o_indice_da_release_Latest_sem_a_API()
    {
        var baixador = new BaixadorFalso();
        var feed = await new OrigemGithubPorDownload("dono/repo", baixador)
            .GetReleaseFeed(NullVelopackLogger.Instance, "GitStationApp", "win");

        var url = Assert.Single(baixador.Urls);
        Assert.StartsWith("https://github.com/dono/repo/releases/latest/download/releases.win.json", url, StringComparison.Ordinal);
        Assert.DoesNotContain("api.github.com", url, StringComparison.Ordinal);
        Assert.Equal("0.2.19", Assert.Single(feed.Assets).Version.ToString());
    }

    [Fact]
    public async Task Baixa_o_pacote_da_release_da_propria_versao()
    {
        var baixador = new BaixadorFalso();
        var pacote = new VelopackAsset { Version = SemanticVersion.Parse("0.2.19"), FileName = "GitStationApp-0.2.19-full.nupkg" };

        await new OrigemGithubPorDownload("dono/repo", baixador)
            .DownloadReleaseEntry(NullVelopackLogger.Instance, pacote, Path.Combine(Path.GetTempPath(), "nao-usado.nupkg"), _ => { });

        Assert.Equal("https://github.com/dono/repo/releases/download/v0.2.19/GitStationApp-0.2.19-full.nupkg", Assert.Single(baixador.Urls));
    }

    sealed class BaixadorFalso : IFileDownloader
    {
        public List<string> Urls { get; } = [];

        public Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null,
            double timeout = 30, CancellationToken cancelToken = default)
        {
            Urls.Add(url);
            return Task.CompletedTask;
        }

        public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) =>
            throw new NotSupportedException();

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30)
        {
            Urls.Add(url);
            return Task.FromResult(Feed);
        }
    }
}
