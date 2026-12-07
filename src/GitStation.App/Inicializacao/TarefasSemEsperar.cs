using System.Windows;

namespace GitStation.App;

/// <summary>
/// Para disparar uma tarefa sem esperar (evento, comando, abertura de janela) sem perder o erro: com <c>_ = AlgoAsync()</c> a
/// exceção só chegava ao log, pelo <c>UnobservedTaskException</c>, quando o coletor passava, e o usuário não via nada.
/// Cancelamento não é erro e fica quieto.
/// </summary>
public static class TarefasSemEsperar
{
    /// <summary>Quem registra e mostra o erro; o <see cref="Inicializacao.TratadorGlobalDeErros"/> se liga aqui ao instalar.</summary>
    public static Action<Exception>? AoFalhar { get; set; }

    public static async void SemEsperar(this Task tarefa)
    {
        try
        {
            await tarefa.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
#pragma warning disable CA1031 // é o ponto que recolhe qualquer erro de tarefa disparada sem espera
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Relatar(ex);
        }
    }

    static void Relatar(Exception erro)
    {
        if (AoFalhar is not { } aoFalhar) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) aoFalhar(erro);
        else dispatcher.BeginInvoke(aoFalhar, erro);
    }
}
