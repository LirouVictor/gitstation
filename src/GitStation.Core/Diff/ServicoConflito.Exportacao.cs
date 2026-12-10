namespace GitStation.Core.Diff;

public sealed partial class ServicoConflito
{
    /// <summary>Exporta os bytes da pasta de trabalho, incluindo os marcadores de conflito e as edições salvas.</summary>
    public async Task<Resultado<Nada>> ExportarAsync(string repo, string arquivo, string destino, CancellationToken cancelar = default)
    {
        var leitura = await _estado.LerAsync(repo, arquivo, cancelar);
        if (!leitura.EhOk) return Resultado.Falha<Nada>(leitura.Erro);
        var estado = leitura.Valor;
        if (estado.Conteudo is not { } bytes)
            return Resultado.Falha<Nada>(Mensagens.Formatar("ConflitoExportarAusente", arquivo));

        string? temporario = null;
        try
        {
            destino = Path.GetFullPath(destino);
            if (string.Equals(destino, estado.Caminho, StringComparison.OrdinalIgnoreCase))
                return Resultado.Falha<Nada>(Mensagens.Ler("ConflitoExportarMesmoArquivo"));

            temporario = Path.Combine(Path.GetDirectoryName(destino)!, $".gitstation-{Guid.NewGuid():N}.tmp");
            await File.WriteAllBytesAsync(temporario, bytes, cancelar);
            cancelar.ThrowIfCancellationRequested();
            File.Move(temporario, destino, overwrite: true);
            return Resultado.Ok();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Resultado.Falha<Nada>(Mensagens.Formatar("ConflitoNaoExportou", arquivo), e.Message);
        }
        finally
        {
            try { if (temporario is not null) File.Delete(temporario); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
