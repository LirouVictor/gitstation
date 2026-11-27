using System.Text;

namespace GitStation.Core.Diff;

public static class EdicaoDaPasta
{
    public static string Texto(ArquivoTexto original)
    {
        var texto = new StringBuilder();
        for (var i = 0; i < original.Linhas.Count; i++)
            texto.Append(original.Linhas[i]).Append(original.Fins[i] switch { FimDeLinha.CrLf => "\r\n", FimDeLinha.Lf => "\n", _ => "" });
        return texto.ToString();
    }

    public static async Task<Resultado<Nada>> SalvarAsync(string repo, string arquivo, ArquivoTexto original, string texto)
    {
        var raiz = Path.GetFullPath(repo);
        var caminho = Path.GetFullPath(arquivo, raiz);
        var relativo = Path.GetRelativePath(raiz, caminho);
        if (Path.IsPathRooted(relativo) || relativo.Split(Path.DirectorySeparatorChar).Any(p => p == ".." || p.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            return Resultado.Falha<Nada>("Selecione um arquivo da área de trabalho.");
        var temporario = Path.Combine(Path.GetDirectoryName(caminho)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            for (string? p = caminho; p is not null && !p.Equals(raiz, StringComparison.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
                if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) return Resultado.Falha<Nada>("O caminho atravessa um link.");
            byte[] Codificar(string conteudo)
            {
                var codificacao = (Encoding)original.Codificacao.Clone();
                codificacao.EncoderFallback = EncoderFallback.ExceptionFallback;
                var bytes = codificacao.GetBytes(conteudo);
                return original.TemBom ? [0xef, 0xbb, 0xbf, .. bytes] : bytes;
            }
            var esperado = Codificar(Texto(original));
            await File.WriteAllBytesAsync(temporario, Codificar(texto));
            using var leitura = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (leitura.Length != esperado.Length) return Resultado.Falha<Nada>("O arquivo mudou no disco. Reabra o diff.");
            var atual = new byte[esperado.Length];
            await leitura.ReadExactlyAsync(atual);
            if (!atual.AsSpan().SequenceEqual(esperado)) return Resultado.Falha<Nada>("O arquivo mudou no disco. Reabra o diff.");
            File.Replace(temporario, caminho, null);
            return Resultado.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EncoderFallbackException)
        {
            return Resultado.Falha<Nada>("Não foi possível salvar o arquivo na codificação original.", ex.Message);
        }
        finally { if (File.Exists(temporario)) File.Delete(temporario); }
    }
}
