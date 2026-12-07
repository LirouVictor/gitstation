namespace GitStation.App.Tests;

public sealed class TarefasSemEsperarTests : IDisposable
{
    readonly Action<Exception>? _anterior = TarefasSemEsperar.AoFalhar;
    readonly TaskCompletionSource<Exception> _relatado = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TarefasSemEsperarTests() => TarefasSemEsperar.AoFalhar = erro => _relatado.TrySetResult(erro);

    public void Dispose() => TarefasSemEsperar.AoFalhar = _anterior;

    [Fact]
    public async Task Erro_de_tarefa_disparada_sem_espera_chega_a_quem_mostra_ao_usuario()
    {
        var erro = new InvalidOperationException("diff não abriu");

        FalharDepoisAsync(erro).SemEsperar();

        (await _relatado.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeSameAs(erro);
    }

    [Fact]
    public async Task Cancelamento_e_sucesso_nao_viram_aviso()
    {
        using var cancelar = new CancellationTokenSource();
        await cancelar.CancelAsync();

        Task.Delay(1000, cancelar.Token).SemEsperar();
        Task.FromException(new OperationCanceledException()).SemEsperar();
        Task.CompletedTask.SemEsperar();
        await Task.Delay(200);

        _relatado.Task.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public void Tratador_global_se_liga_ao_auxiliar_e_mostra_o_erro()
    {
        string? mostrada = null;
        var tratador = new Inicializacao.TratadorGlobalDeErros(
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, @"C:\x\logs", m => mostrada = m);

        tratador.LigarTarefasSemEsperar();
        TarefasSemEsperar.AoFalhar!(new InvalidOperationException("histórico falhou"));

        mostrada.Should().Contain("histórico falhou").And.Contain(@"C:\x\logs");
    }

    static async Task FalharDepoisAsync(Exception erro)
    {
        await Task.Yield();
        throw erro;
    }
}
