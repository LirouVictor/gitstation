using System.Globalization;
using System.Text;

namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    async Task<bool> RevisoesExcedemLimiteAsync(string repo, string? antes, string? depois, CancellationToken cancelar)
    {
        var objetos = new[] { antes, depois }.OfType<string>().ToArray();
        if (objetos.Length == 0) return false;
        var comando = Git.Em(repo).Comando("cat-file");
        var tamanhos = objetos.Any(o => o.Contains('\n'))
            ? await ConsultarTamanhosSeparadamenteAsync(comando, objetos, cancelar)
            : await ConsultarTamanhosEmLoteAsync(comando, objetos, cancelar);
        return tamanhos.Length == objetos.Length && tamanhos.All(t => t is not null) && tamanhos.Any(t => t > LimiteDeBytes);
    }

    async Task<long?[]> ConsultarTamanhosEmLoteAsync(GitArgs comando, string[] objetos, CancellationToken cancelar)
    {
        var entrada = Encoding.UTF8.GetBytes(string.Join('\n', objetos) + "\n");
        var resposta = await git.ExecutarBrutoAsync(comando.Opcao("--batch-check=%(objecttype) %(objectsize)").ComEntrada(entrada), cancelar);
        cancelar.ThrowIfCancellationRequested();
        return resposta.Sucesso
            ? resposta.Texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(LerTamanhoDeBlob).ToArray() : [];
    }

    async Task<long?[]> ConsultarTamanhosSeparadamenteAsync(GitArgs comando, string[] objetos, CancellationToken cancelar)
    {
        var tamanhos = new long?[objetos.Length];
        for (var i = 0; i < objetos.Length; i++)
        {
            var tipo = await git.ExecutarBrutoAsync(comando.Opcao("-t").Argumento(objetos[i]), cancelar);
            if (!tipo.Sucesso || tipo.Texto.Trim() != "blob") break;
            var tamanho = await git.ExecutarBrutoAsync(comando.Opcao("-s").Argumento(objetos[i]), cancelar);
            if (!tamanho.Sucesso) break;
            tamanhos[i] = LerTamanhoDeBlob("blob " + tamanho.Texto);
        }
        cancelar.ThrowIfCancellationRequested();
        return tamanhos;
    }

    static long? LerTamanhoDeBlob(string resposta) => resposta.StartsWith("blob ", StringComparison.Ordinal)
        && long.TryParse(resposta.AsSpan(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tamanho)
        ? tamanho : null;
}
