namespace GitStation.Core.Repos;

/// <summary>Clona numa pasta vazia. Se o clone falhar ou exceder o tempo, esvazia a pasta para permitir nova tentativa.</summary>
public sealed class ClonagemDeRepositorio(IGit git)
{
    static readonly EnumerationOptions _tudo = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
    };

    public async Task<Resultado<SaidaProcesso>> ClonarAsync(string origem, string destino, CancellationToken cancelar = default)
    {
        if (Directory.Exists(destino) && Directory.EnumerateFileSystemEntries(destino).Any())
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("CloneDestinoOcupado"), Mensagens.Ler("CloneEscolhaVazia"));

        var args = Git.Em(destino).Comando("clone").Caminhos([origem, destino]).ComTimeout(ConsultasGit.TempoLongo);
        var resultado = await git.ExecutarAsync(args, cancelar);
        if (!resultado.EhOk) Esvaziar(destino);
        return resultado;
    }

    // A pasta estava vazia antes do clone: tudo nela veio do clone interrompido. Objetos do Git são somente leitura no Windows.
    static void Esvaziar(string pasta)
    {
        try
        {
            if (!Directory.Exists(pasta)) return;
            foreach (var arquivo in Directory.EnumerateFiles(pasta, "*", _tudo)) File.SetAttributes(arquivo, FileAttributes.Normal);
            foreach (var filha in Directory.EnumerateDirectories(pasta)) Directory.Delete(filha, recursive: true);
            foreach (var arquivo in Directory.EnumerateFiles(pasta)) File.Delete(arquivo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
