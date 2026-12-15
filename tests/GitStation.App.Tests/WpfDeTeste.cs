using System.Windows.Threading;
using System.Windows;

namespace GitStation.App.Tests;

/// <summary>Executa os testes WPF no mesmo dispatcher, inclusive quando compartilham recursos da aplicação.</summary>
public static class WpfDeTeste
{
    static readonly Lazy<Dispatcher> _tela = new(IniciarDispatcher);
    static readonly object _trava = new();

    public static void Executar(Action corpo)
    {
        lock (_trava) _tela.Value.Invoke(corpo);
    }

    /// <summary>Corpo assíncrono (WebView2, por exemplo): roda no dispatcher da tela e espera terminar.</summary>
    public static void ExecutarAsync(Func<Task> corpo)
    {
        lock (_trava) _tela.Value.InvokeAsync(corpo).Task.Unwrap().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Sempre na thread do dispatcher: o <see cref="Application"/> fica visível em <c>Application.Current</c> assim que nasce, antes
    /// dos dicionários. Chamado de outra thread, um teste que já rodava na tela via o app sem os estilos (Texto.Legenda não encontrado).
    /// </summary>
    public static void CarregarRecursosDoApp()
    {
        if (!_tela.Value.CheckAccess())
        {
            _tela.Value.Invoke(CarregarRecursosDoApp);
            return;
        }

        if (Application.Current is not null) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var recursos = app.Resources.MergedDictionaries;
        recursos.Add(new Wpf.Ui.Markup.ThemesDictionary());
        recursos.Add(new Wpf.Ui.Markup.ControlsDictionary());
        recursos.Add(new ResourceDictionary { Source = new Uri("/GitStation;component/Tema/DesignSystem.xaml", UriKind.Relative) });
    }

    static Dispatcher IniciarDispatcher()
    {
        var pronta = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            // Toda janela de teste nasce fora da tela e sem tomar o foco (GITSTATION_JANELAS_FORA_DA_TELA=0 mostra, para depurar).
            if (!Controles.JanelasForaDaTela.DesligadoPeloAmbiente) Controles.JanelasForaDaTela.Ligar();
            pronta.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return pronta.Task.GetAwaiter().GetResult();
    }
}
