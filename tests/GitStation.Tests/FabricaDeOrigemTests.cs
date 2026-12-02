using GitStation.Core.Atualizacao;
using Velopack.Sources;

namespace GitStation.Tests;

public class FabricaDeOrigemTests
{
    [Theory]
    [InlineData("github:dono/repo", typeof(OrigemGithubPorDownload))]
    [InlineData("https://exemplo.com/feed", typeof(SimpleWebSource))]
    [InlineData(@"C:\feed", typeof(SimpleFileSource))]
    public void Cada_forma_de_origem_vira_a_fonte_certa(string origem, Type esperado) =>
        Assert.IsType(esperado, FabricaDeOrigem.Criar(origem, token: null, considerarPreReleases: false));

    [Theory]
    [InlineData("token", false)]
    [InlineData(null, true)]
    public void Github_com_token_ou_pre_releases_continua_pela_API(string? token, bool preReleases) =>
        Assert.IsType<GithubSource>(FabricaDeOrigem.Criar("github:dono/repo", token, preReleases));
}
