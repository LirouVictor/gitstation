namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Pedidos de texto ao JS em andamento, cada um com seu número: dois Salvar seguidos não deixam o primeiro esperando,
/// a queda do editor e o fechamento encerram todos, e um renderizador travado (vivo, mas sem responder) esgota o prazo.
/// Os dois casos chegam como <see cref="EditorParouException"/>: nada foi gravado.
/// </summary>
internal sealed class PedidosDeTexto(TimeSpan prazo)
{
    internal static readonly TimeSpan PrazoPadrao = TimeSpan.FromSeconds(10);

    public PedidosDeTexto() : this(PrazoPadrao) { }

    readonly Dictionary<int, TaskCompletionSource<string>> _pendentes = [];
    int _ultimo;

    internal int Pendentes => _pendentes.Count;

    internal (int Numero, Task<string> Texto) Novo()
    {
        var espera = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendentes[++_ultimo] = espera;
        return (_ultimo, EsperarAsync(_ultimo, espera.Task));
    }

    async Task<string> EsperarAsync(int numero, Task<string> resposta)
    {
        try { return await resposta.WaitAsync(prazo); }
        catch (TimeoutException)
        {
            _pendentes.Remove(numero);
            throw new EditorParouException(semResposta: true);
        }
    }

    internal void Responder(int numero, string texto)
    {
        if (_pendentes.Remove(numero, out var espera)) espera.TrySetResult(texto);
    }

    internal void Falhar()
    {
        foreach (var espera in _pendentes.Values) espera.TrySetException(new EditorParouException());
        _pendentes.Clear();
    }
}