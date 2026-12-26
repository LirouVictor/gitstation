using System.IO;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>O cartão da versão mínima do Git: aparece na abertura, sai ao dispensar e não volta quando a grade é relida.</summary>
public sealed class AvisoDaVersaoDoGitTests : IDisposable
{
    readonly DirectoryInfo _pasta = Directory.CreateTempSubdirectory("gs-aviso-git-");

    public void Dispose() => _pasta.Delete(recursive: true);

    [Fact]
    public void Git_antigo_avisa_com_as_duas_versoes_ate_dispensar() => ComGit("git version 2.44.1.windows.1", async (modelo, runner) =>
    {
        modelo.VersaoDoGit.Should().Be("git 2.44.1.windows.1");
        modelo.TemAvisoDoGit.Should().BeTrue();
        modelo.AvisoDoGit.Should().Contain("2.44.1.windows.1").And.Contain("2.45").And.Contain("cherry-pick");

        modelo.DispensarAvisoDoGitCommand.Execute(null);
        await modelo.Grade.AtualizarAsync();
        modelo.AtualizarTempos();

        modelo.TemAvisoDoGit.Should().BeFalse();
        runner.Comandos.Should().ContainSingle(c => c.Argumentos.Contains("--version"));
    });

    [Theory]
    [InlineData("git version 2.45.0.windows.1")]
    [InlineData("git version 2.53.0.windows.1")]
    [InlineData("desconhecida")]
    [InlineData(null)]
    public void Versao_suficiente_ilegivel_ou_ausente_nao_avisa(string? linha) => ComGit(linha, (modelo, _) =>
    {
        modelo.VersaoDoGit.Should().NotBeEmpty();
        modelo.TemAvisoDoGit.Should().BeFalse();
        return Task.CompletedTask;
    });

    void ComGit(string? linha, Func<JanelaPrincipalViewModel, RunnerFalso, Task> corpo) => WpfDeTeste.ExecutarAsync(async () =>
    {
        var projetos = _pasta.CreateSubdirectory("projetos").FullName;
        using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", projetos]), new PastaDeDados(Path.Combine(_pasta.FullName, "dados")));
        var runner = new RunnerFalso(_ => linha is null ? SaidaProcesso.NaoIniciou("sem git") : RunnerFalso.Saida(0, linha + "\n"));
        var ssh = servicos.GetRequiredService<IAmbienteSsh>();
        using var modelo = ActivatorUtilities.CreateInstance<JanelaPrincipalViewModel>(servicos, new InformacoesDoAmbiente(new GitExecutor(runner, ssh), ssh));
        for (var i = 0; i < 100 && modelo.ModoSsh.Length == 0; i++) await Task.Delay(20);
        await corpo(modelo, runner);
    });
}
