using GitStation.Core.Configuracoes;

namespace GitStation.Core.Repos;

/// <summary>Configuração SSH do GitStation. Aplica-se apenas aos processos Git do aplicativo.</summary>
public sealed class AmbienteSshConfigurado(ServicoDeConfiguracoes configuracoes) : IAmbienteSsh
{
    static readonly IReadOnlyDictionary<string, string?> _vazio = new Dictionary<string, string?>();

    public Task<IReadOnlyDictionary<string, string?>> ObterAsync(CancellationToken cancelar = default) =>
        Task.FromResult(Criar(configuracoes.Atual.Ssh));

    public static IReadOnlyDictionary<string, string?> Criar(ConfigDeSsh config)
    {
        if (config.Cliente == ClienteSsh.DoGit) return _vazio;

        var comando = config.Cliente == ClienteSsh.Plink
            ? Aspas(Plink(config.ExecutavelPlink)) + " -batch" + (config.ChavePpk.Length == 0 ? "" : " -i " + Aspas(config.ChavePpk))
            : Aspas(OpenSsh()) + " -o BatchMode=yes";
        return new Dictionary<string, string?>
        {
            ["GIT_SSH_COMMAND"] = comando,
            ["GIT_SSH_VARIANT"] = config.Cliente == ClienteSsh.Plink ? "plink" : "ssh",
        };
    }

    static string OpenSsh()
    {
        var padrao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe");
        return File.Exists(padrao) ? padrao : "ssh";
    }

    static string Plink(string configurado)
    {
        if (configurado.Length != 0) return configurado;
        var padrao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PuTTY", "plink.exe");
        return File.Exists(padrao) ? padrao : "plink.exe";
    }

    // GIT_SSH_COMMAND passa pelo shell do Git for Windows. Aspas simples também protegem espaços e metacaracteres.
    static string Aspas(string caminho) => "'" + caminho.Replace('\\', '/').Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
