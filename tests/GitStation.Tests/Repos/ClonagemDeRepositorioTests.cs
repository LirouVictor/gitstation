namespace GitStation.Tests.Repos;

public sealed class ClonagemDeRepositorioTests : IDisposable
{
    readonly DirectoryInfo _destino = Directory.CreateTempSubdirectory("gitstation-clone-");

    sealed class SshVazio : IAmbienteSsh
    {
        public Task<IReadOnlyDictionary<string, string?>> ObterAsync(CancellationToken cancelar = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(new Dictionary<string, string?>());
    }

    static bool EhClone(ComandoProcesso comando) => comando.Argumentos.Contains("clone");

    public void Dispose()
    {
        foreach (var arquivo in _destino.EnumerateFiles("*", SearchOption.AllDirectories)) arquivo.Attributes = FileAttributes.Normal;
        _destino.Delete(recursive: true);
    }

    [Fact]
    public async Task Clone_usa_o_tempo_longo_dos_comandos_de_rede()
    {
        var runner = new RunnerFalso();

        var resultado = await new ClonagemDeRepositorio(new GitExecutor(runner, new SshVazio()))
            .ClonarAsync("https://github.com/conta/repo.git", _destino.FullName);

        resultado.EhOk.Should().BeTrue();
        runner.Comandos.Single(EhClone).Timeout.Should().Be(ConsultasGit.TempoLongo);
    }

    [Fact]
    public async Task Clone_interrompido_esvazia_a_pasta_para_nova_tentativa()
    {
        var runner = new RunnerFalso(comando =>
        {
            if (!EhClone(comando)) return RunnerFalso.Saida(1);
            var objeto = Path.Combine(_destino.FullName, ".git", "objects", "pack", "parcial.pack");
            Directory.CreateDirectory(Path.GetDirectoryName(objeto)!);
            File.WriteAllText(objeto, "parcial");
            File.SetAttributes(objeto, FileAttributes.ReadOnly);
            return RunnerFalso.Saida(128, erro: "fatal: early EOF");
        });

        var resultado = await new ClonagemDeRepositorio(new GitExecutor(runner, new SshVazio()))
            .ClonarAsync("https://github.com/conta/repo.git", _destino.FullName);

        resultado.EhOk.Should().BeFalse();
        _destino.Exists.Should().BeTrue();
        _destino.EnumerateFileSystemInfos().Should().BeEmpty();
    }

    [Fact]
    public async Task Clone_recusa_pasta_ocupada_sem_tocar_nos_arquivos()
    {
        var existente = Path.Combine(_destino.FullName, "meu-arquivo.txt");
        File.WriteAllText(existente, "não apagar");
        var runner = new RunnerFalso();

        var resultado = await new ClonagemDeRepositorio(new GitExecutor(runner, new SshVazio()))
            .ClonarAsync("https://github.com/conta/repo.git", _destino.FullName);

        resultado.EhOk.Should().BeFalse();
        runner.Comandos.Should().BeEmpty();
        File.ReadAllText(existente).Should().Be("não apagar");
    }
}
