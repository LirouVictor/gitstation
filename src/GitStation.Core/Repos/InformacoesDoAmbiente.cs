namespace GitStation.Core.Repos;

/// <summary>O que a barra de status mostra do ambiente: versão do git e como o SSH foi resolvido.</summary>
public sealed class InformacoesDoAmbiente(IGit git, IAmbienteSsh ssh)
{
    public Task<VersaoGit> VersaoDoGitAsync(CancellationToken cancelar = default) => VersaoGit.LerAsync(git, cancelar);

    public async Task<string> ModoSshAsync(CancellationToken cancelar = default)
    {
        var variaveis = await ssh.ObterAsync(cancelar);
        if (variaveis.TryGetValue("GIT_SSH", out var plink) && !string.IsNullOrEmpty(plink)) return "SSH: Pageant (TortoiseGitPlink)";
        if (variaveis.TryGetValue("GIT_SSH_VARIANT", out var variante))
            return variante == "plink" ? Mensagens.Ler("AmbienteSshPlink") : "SSH: OpenSSH";
        return variaveis.TryGetValue("GIT_SSH_COMMAND", out var comando) && !string.IsNullOrEmpty(comando)
            ? "SSH: OpenSSH (GIT_SSH_COMMAND)"
            : Mensagens.Ler("AmbienteSshUsuario");
    }
}
