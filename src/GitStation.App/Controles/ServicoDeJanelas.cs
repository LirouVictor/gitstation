using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GitStation.Core.Interacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Controles;

/// <summary>Janela que recebe o parâmetro de <see cref="IServicoDeJanelas.Abrir"/>.</summary>
public interface IJanelaComParametro
{
    void Receber(object? parametro);
}

/// <summary>Janela de diálogo que entrega um resultado ao fechar (nulo se cancelada).</summary>
public interface IJanelaComResultado
{
    object? Resultado { get; }
}

/// <summary>Liga um id de janela ao tipo que o DI cria. Registrada com <c>AddJanela&lt;T&gt;("id")</c>.</summary>
public sealed record RegistroDeJanela(string Id, Type Tipo, bool Independente = false, bool PermiteVarias = false);

public static class JanelasExtensions
{
    public static IServiceCollection AddJanela<TJanela>(this IServiceCollection servicos, string id, bool independente = false)
        where TJanela : Window =>
        servicos.AddTransient<TJanela>().AddSingleton(new RegistroDeJanela(id, typeof(TJanela), independente));
}

/// <summary>Abre janelas pelo id e acompanha as instâncias que ele mesmo abriu.</summary>
public sealed class ServicoDeJanelas(IServiceProvider servicos, IEnumerable<RegistroDeJanela> registros) : IServicoDeJanelas
{
    readonly Dictionary<string, RegistroDeJanela> _registros = registros.ToDictionary(r => r.Id);
    readonly Dictionary<string, List<Window>> _abertas = [];

    static Dispatcher Tela => Application.Current.Dispatcher;

    public void Abrir(string janelaId, object? parametro = null) => Tela.Invoke(() =>
    {
        // Desabilitada = presa atrás de um diálogo modal aberto depois dela (o editor de conflito, por exemplo; o ShowDialog
        // desliga as outras janelas no Win32, sem mexer no IsEnabled do WPF): reaproveitá-la
        // a deixaria inalcançável. Abre outra, com a janela ativa de dona.
        var aberta = _abertas.GetValueOrDefault(janelaId)?.LastOrDefault(j => j is not JanelaBase { Fechando: true } && Alcancavel(j));
        if (aberta is not null && !_registros[janelaId].PermiteVarias)
        {
            (aberta as IJanelaComParametro)?.Receber(parametro);
            Restaurar(aberta);
            return;
        }

        var janela = Criar(janelaId, parametro);
        if (_registros[janelaId].Independente) PrepararIndependente(janela);
        else CentralizarNaDona(janela, JanelaAtiva());
        janela.Show();
    });

    public async Task<object?> AbrirDialogoAsync(string janelaId, object? parametro = null) =>
        await await Tela.InvokeAsync(async () =>
        {
            var janela = Criar(janelaId, parametro);
            if (janela is JanelaBase baseDaJanela) baseDaJanela.FechaComEsc = true;
            if (_registros[janelaId].Independente)
            {
                await MostrarAteFecharAsync(janela);
                return (janela as IJanelaComResultado)?.Resultado;
            }
            CentralizarNaDona(janela, JanelaAtiva(), modal: true);
            // Pela fila do Dispatcher para não prender quem chamou dentro do laço modal do ShowDialog.
            await Tela.InvokeAsync(() => janela.ShowDialog());
            return (janela as IJanelaComResultado)?.Resultado;
        });

    internal static async Task MostrarAteFecharAsync(Window janela)
    {
        PrepararIndependente(janela);
        var fechada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        janela.Closed += (_, _) => fechada.TrySetResult();
        janela.Show();
        await fechada.Task;
    }

    internal static void Restaurar(Window janela)
    {
        if (janela.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(janela);
        janela.Activate();
    }

    static void PrepararIndependente(Window janela)
    {
        janela.ShowInTaskbar = true;
        if (janela.WindowStartupLocation == WindowStartupLocation.CenterOwner)
            janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    static Window? JanelaAtiva() =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(j => j.IsActive) ?? Application.Current.MainWindow;

    /// <summary>
    /// Põe a janela sobre a dona. Janela avulsa (não modal) ganha botão próprio na barra de tarefas: janela com dona e sem
    /// botão, ao minimizar, vira uma barrinha de título no canto inferior esquerdo da tela (comportamento do Windows).
    /// Diálogo modal fica fora da barra; minimizá-lo minimiza a dona, que o leva junto e o traz de volta ao restaurar.
    /// </summary>
    internal static void CentralizarNaDona(Window janela, Window? dona, bool modal = false)
    {
        if (dona is null || dona == janela || new System.Windows.Interop.WindowInteropHelper(dona).Handle == IntPtr.Zero) return;
        janela.Owner = dona;
        janela.ShowInTaskbar = !modal;
        if (janela is not JanelaBase { PosicaoLembrada: true } and not Modulos.Diff.JanelaDiff { PosicaoLembrada: true })
            janela.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (!modal)
        {
            if (janela is JanelaBase janelaBase) janelaBase.TransferirFocoAoFechar = true;
            else janela.Closing += (_, e) => { if (!e.Cancel) PrepararFechamentoVisual(janela, transferirFoco: true); };
            return;
        }

        janela.StateChanged += (_, _) => MinimizarJuntoComADona(janela, dona);

        var fechouEmPrimeiroPlano = false;
        janela.Closing += (_, e) =>
        {
            fechouEmPrimeiroPlano = janela.IsActive;
            if (!e.Cancel && janela is not JanelaBase) PrepararFechamentoVisual(janela);
        };
        janela.Closed += (_, _) =>
        {
            if (!fechouEmPrimeiroPlano || dona.Dispatcher.HasShutdownStarted) return;
            _ = dona.Dispatcher.InvokeAsync(() =>
            {
                var ativa = Application.Current?.Windows.OfType<Window>().FirstOrDefault(j => j.IsActive);
                if (PodeReativarDona(dona.IsVisible, dona.IsEnabled, dona.WindowState, ativa is not null))
                    dona.Activate();
            }, DispatcherPriority.Background);
        };
    }

    // Evita que a animação nativa de saída se sobreponha ao fechamento do conteúdo WPF ou WebView2.
    internal static void PrepararFechamentoVisual(Window janela, bool transferirFoco = false)
    {
        var handle = new WindowInteropHelper(janela).Handle;
        if (handle == IntPtr.Zero) return;
        const int transicoesDesativadas = 3; // DWMWA_TRANSITIONS_FORCEDISABLED
        var habilitado = 1;
        _ = DwmSetWindowAttribute(handle, transicoesDesativadas, in habilitado, sizeof(int));

        // Enquanto a filha ainda tem o foco, a dona pode assumir sem o Windows ativar outro app no intervalo.
        if (transferirFoco && janela.IsActive && janela.WindowState != WindowState.Minimized && !janela.Dispatcher.HasShutdownStarted)
            DonaDisponivel(janela.Owner)?.Activate();
    }

    internal static Window? DonaDisponivel(Window? dona)
    {
        for (; dona is not null; dona = dona.Owner)
        {
            if (dona is not JanelaBase { Fechando: true } && PodeReativarDona(dona.IsVisible, dona.IsEnabled, dona.WindowState, false))
                return dona;
        }
        return null;
    }

    internal static bool Alcancavel(Window janela) =>
        janela.IsEnabled && new WindowInteropHelper(janela).Handle is var handle && (handle == IntPtr.Zero || IsWindowEnabled(handle));

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool IsWindowEnabled(IntPtr janela);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int DwmSetWindowAttribute(IntPtr janela, int atributo, in int valor, int tamanho);

    internal static void MinimizarJuntoComADona(Window janela, Window dona)
    {
        if (janela.WindowState != WindowState.Minimized) return;
        janela.WindowState = WindowState.Normal;
        dona.WindowState = WindowState.Minimized;
    }

    internal static bool PodeReativarDona(bool visivel, bool habilitada, WindowState estado, bool existeJanelaAtiva) =>
        visivel && habilitada && estado != WindowState.Minimized && !existeJanelaAtiva;

    public void Fechar(string janelaId) => Tela.Invoke(() =>
    {
        _abertas.GetValueOrDefault(janelaId)?.LastOrDefault()?.Close();
    });

    Window Criar(string janelaId, object? parametro)
    {
        if (!_registros.TryGetValue(janelaId, out var registro))
            throw new InvalidOperationException($"Janela '{janelaId}' não registrada.");

        var janela = (Window)servicos.GetRequiredService(registro.Tipo);
        (janela as IJanelaComParametro)?.Receber(parametro);
        if (!_abertas.TryGetValue(janelaId, out var abertas)) _abertas.Add(janelaId, abertas = []);
        abertas.Add(janela);
        janela.Closed += (_, _) =>
        {
            abertas.Remove(janela);
            if (abertas.Count == 0) _abertas.Remove(janelaId);
        };
        return janela;
    }
}
