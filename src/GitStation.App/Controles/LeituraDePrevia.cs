namespace GitStation.App.Controles;

/// <summary>Uma prévia por vez. Cada leitura encerra a anterior e descarta o próprio token ao terminar.</summary>
internal sealed class LeituraDePrevia
{
    CancellationTokenSource? _emCurso;

    internal async Task LerAsync(Func<CancellationToken, Task> ler)
    {
        Cancelar();
        using var pedido = new CancellationTokenSource();
        _emCurso = pedido;
        try { await ler(pedido.Token); }
        catch (OperationCanceledException) when (pedido.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_emCurso, pedido)) _emCurso = null;
        }
    }

    internal void Cancelar()
    {
        var anterior = _emCurso;
        _emCurso = null;
        anterior?.Cancel();
    }
}
