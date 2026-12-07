namespace GitStation.Core.Diff;

internal static class GravacaoDoConflito
{
    public static async Task<Resultado<Nada>> TrocarAsync(EstadoDoConflito anterior, EstadoDoConflito novo, CancellationToken cancelar)
    {
        var caminho = anterior.Caminho;
        var temporario = Path.Combine(Path.GetDirectoryName(caminho)!, $".gitstation-{Guid.NewGuid():N}.tmp");
        try
        {
            if (novo.Conteudo is not null) await File.WriteAllBytesAsync(temporario, novo.Conteudo, cancelar);
            if (anterior.Conteudo is null)
            {
                // A movimentação sem sobrescrita também protege se o arquivo apareceu desde a conferência.
                if (novo.Conteudo is not null) File.Move(temporario, caminho);
                return Resultado.Ok();
            }

            using var leitura = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (leitura.Length != anterior.Conteudo.Length)
                return Resultado.Falha<Nada>(LeitorDoEstadoDoConflito.Mudou);
            var atual = new byte[anterior.Conteudo.Length];
            await leitura.ReadExactlyAsync(atual, cancelar);
            if (!atual.AsSpan().SequenceEqual(anterior.Conteudo))
                return Resultado.Falha<Nada>(LeitorDoEstadoDoConflito.Mudou);
            if (novo.Conteudo is null) File.Delete(caminho);
            else File.Replace(temporario, caminho, null);
            return Resultado.Ok();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Resultado.Falha<Nada>(Mensagens.Formatar("ConflitoNaoGravou", Path.GetFileName(caminho)), e.Message);
        }
        finally
        {
            try { if (File.Exists(temporario)) File.Delete(temporario); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
