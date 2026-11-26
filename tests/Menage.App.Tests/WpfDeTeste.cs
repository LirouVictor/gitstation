using System.Windows.Threading;

namespace Menage.App.Tests;

/// <summary>Executa os testes WPF no mesmo dispatcher, inclusive quando compartilham recursos da aplicação.</summary>
public static class WpfDeTeste
{
    static readonly Lazy<Dispatcher> _tela = new(IniciarDispatcher);
    static readonly object _trava = new();

    public static void Executar(Action corpo)
    {
        lock (_trava) _tela.Value.Invoke(corpo);
    }

    static Dispatcher IniciarDispatcher()
    {
        var pronta = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            pronta.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return pronta.Task.GetAwaiter().GetResult();
    }
}
