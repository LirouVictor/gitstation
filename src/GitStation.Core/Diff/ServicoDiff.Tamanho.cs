using System.Globalization;
using System.Text;

namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    /// <summary>Cabe: todos os objetos são blobs dentro do limite. Desconhecido: algum não respondeu como blob (ausente, árvore, falha).</summary>
    enum TamanhoDasRevisoes { Desconhecido, Cabe, Excede }

    async Task<TamanhoDasRevisoes> MedirRevisoesAsync(string repo, string? antes, string? depois, CancellationToken cancelar)
    {
        var objetos = new[] { antes, depois }.OfType<string>().ToArray();
        if (objetos.Length == 0) return TamanhoDasRevisoes.Desconhecido;
        var comando = Git.Em(repo).Comando("cat-file");
        var tamanhos = objetos.Any(o => o.Contains('\n'))
            ? await ConsultarTamanhosSeparadamenteAsync(comando, objetos, cancelar)
            : await ConsultarTamanhosEmLoteAsync(comando, objetos, cancelar);
        if (tamanhos.Length != objetos.Length || tamanhos.Any(t => t is null)) return TamanhoDasRevisoes.Desconhecido;
        return tamanhos.Any(t => t > LimiteDeBytes) ? TamanhoDasRevisoes.Excede : TamanhoDasRevisoes.Cabe;
    }

    /// <summary>
    /// Lê os lados do diff de revisões. Com os dois já medidos como blobs dentro do limite, num só <c>git cat-file --batch</c>;
    /// senão (ou se o lote não fechar), um <c>cat-file blob</c> por lado, que devolve o erro do git para o lado que falhou.
    /// </summary>
    async Task<(Resultado<byte[]>? Antes, Resultado<byte[]>? Depois)> LerRevisoesAsync(
        string repo, string? antes, string? depois, TamanhoDasRevisoes tamanho, CancellationToken cancelar)
    {
        if (tamanho == TamanhoDasRevisoes.Cabe && antes is not null && depois is not null
            && EstagiosDoConflito.PodeLerEmLote(antes) && EstagiosDoConflito.PodeLerEmLote(depois))
        {
            var entrada = Encoding.UTF8.GetBytes($"{antes}\n{depois}\n");
            var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cat-file").Opcao("--batch").ComEntrada(entrada), cancelar);
            cancelar.ThrowIfCancellationRequested();
            if (saida.Sucesso && EstagiosDoConflito.Ler(saida.Saida, 2) is [{ Conteudo: { } ladoAntes }, { Conteudo: { } ladoDepois }])
                return (Resultado.Ok(ladoAntes), Resultado.Ok(ladoDepois));
        }
        var lidoAntes = antes is null ? null : await LerObjetoAsync(repo, antes, cancelar);
        cancelar.ThrowIfCancellationRequested();
        var lidoDepois = depois is null ? null : await LerObjetoAsync(repo, depois, cancelar);
        cancelar.ThrowIfCancellationRequested();
        return (lidoAntes, lidoDepois);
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
