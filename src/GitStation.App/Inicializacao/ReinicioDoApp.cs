using System.Diagnostics;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Inicializacao;

/// <summary>Fecha o GitStation e abre de novo (ex.: para aplicar o idioma escolhido).</summary>
public interface IReinicioDoApp
{
    /// <summary>Null quando o fechamento começou; senão, o motivo para mostrar ao usuário (vazio: alguém desistiu de fechar).</summary>
    Task<string?> ReiniciarAsync();

    /// <summary>
    /// Fecha as janelas avulsas pelo caminho normal, para que as edições não salvas perguntem antes. Devolve o título da
    /// que ficou aberta (o usuário desistiu ou a janela ainda está ocupada), ou nulo se todas fecharam.
    /// </summary>
    Task<string?> JanelaQueFicouAbertaAsync();
}

/// <summary>
/// Fecha as janelas pelo caminho normal (as Configurações ainda perguntam sobre o que não foi salvo), depois a principal.
/// A nova instância só é aberta no <c>OnExit</c>, quando o mutex da instância única e os arquivos já foram liberados:
/// aberta antes, ela acharia a instância antiga e sairia.
/// </summary>
public sealed class ReinicioDoApp(CoordenadorDeOperacoes operacoes) : IReinicioDoApp
{
    public async Task<string?> ReiniciarAsync()
    {
        if (operacoes.EmAndamento) return Textos.Ler("ReiniciarAguardarGit");
        if (Application.Current is not App app || app.MainWindow is not { } principal) return "";
        if (await JanelaQueFicouAbertaAsync() is not null) return "";
        app.ReabrirAoSair = true;
        if (await FecharAsync(principal)) return null;
        app.ReabrirAoSair = false;
        return "";
    }

    public async Task<string?> JanelaQueFicouAbertaAsync()
    {
        if (Application.Current is not { } app) return null;
        foreach (var janela in app.Windows.OfType<Window>().Where(j => j != app.MainWindow).ToList())
            if (!await FecharAsync(janela)) return janela.Title ?? "";
        return null;
    }

    static Task<bool> FecharAsync(Window janela)
    {
        if (PresentationSource.FromVisual(janela) is null) return Task.FromResult(true);
        var fechada = new TaskCompletionSource<bool>();
        janela.Closed += (_, _) => fechada.TrySetResult(true);
        janela.Close();
        // A JanelaBase fecha depois da animação de saída; sem animação em curso, alguém vetou.
        if (!fechada.Task.IsCompleted && janela is not JanelaBase { Fechando: true }) fechada.TrySetResult(false);
        return fechada.Task;
    }

    /// <summary>Os mesmos argumentos (pasta de dados, projetos, tema), menos o de abrir minimizado: quem reinicia quer ver a janela.</summary>
    public static IReadOnlyList<string> ArgumentosParaReabrir(IEnumerable<string> atuais) =>
        [.. atuais.Where(a => !string.Equals(a, "--bandeja", StringComparison.OrdinalIgnoreCase))];

    public static void AbrirNovaInstancia()
    {
        if (Environment.ProcessPath is not { } exe) return;
        var inicio = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var argumento in ArgumentosParaReabrir(Environment.GetCommandLineArgs().Skip(1))) inicio.ArgumentList.Add(argumento);
        Process.Start(inicio)?.Dispose();
    }
}
