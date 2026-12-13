using System.IO;
using GitStation.Core.Armazenamento;
using Microsoft.Web.WebView2.Core;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// Um ambiente WebView2 para o app inteiro: todas as janelas de diff dividem o mesmo navegador, GPU e rede (só o
/// renderizador é por janela). Quando a última janela fecha, o WebView2 encerra os processos sozinho.
/// </summary>
internal static class AmbienteMonaco
{
    internal const string Host = "monaco.gitstation.local";
    internal const string Endereco = "https://" + Host + "/index.html";
    // Sem navegação, preenchimento automático nem SmartScreen: o conteúdo é só o diff local.
    const string ArgumentosBase = "--disable-background-networking --disable-features=msSmartScreenProtection";
    static Task<CoreWebView2Environment>? _ambiente;
    static string? _argumentos;
    static string? _perfil;

    /// <summary>Testes usam uma pasta própria, para não dividir o navegador com o GitStation aberto na máquina.</summary>
    internal static string? PastaDoNavegador { get; set; }

    /// <summary>
    /// "GPU no processo do navegador", lida uma vez na inicialização do app (vale ao reabrir o GitStation). Sem ela
    /// (testes), desligada, como o padrão.
    /// </summary>
    internal static bool GpuNoNavegador { get; set; }

    internal static string Pasta => Path.Combine(AppContext.BaseDirectory, "Monaco");

    internal static bool ArquivosPresentes => File.Exists(Path.Combine(Pasta, "index.html"));

    /// <summary>Versão do WebView2 Runtime instalado, ou nulo se ele estiver ausente.</summary>
    internal static string? VersaoDoRuntime()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { return null; }
    }

    // GPU no processo do navegador (opção, desligada por padrão): um processo a menos, ~38 MiB a menos com 1 diff e ~75 MiB com 3, sem perda de
    // fluidez (medido em 2026-12-13). Se ela cair, leva o navegador junto; reabrir o diff já sobe um novo.
    internal static string Argumentos(bool gpuNoNavegador) =>
        gpuNoNavegador ? ArgumentosBase + " --in-process-gpu" : ArgumentosBase;

    /// <summary>
    /// Cada valor da opção tem o seu perfil: dois processos com opções diferentes (o app aberto desde antes da troca e um
    /// --diff/--conflito novo, ou uma versão antiga) não dividem a pasta, que o WebView2 recusaria (0x8007139F). Sem a
    /// opção, a pasta é a de sempre, com os mesmos argumentos das versões anteriores.
    /// </summary>
    internal static string Perfil(string pasta, bool gpuNoNavegador) => gpuNoNavegador ? pasta + "-gpu-no-navegador" : pasta;

    internal static Task<CoreWebView2Environment> ObterAsync()
    {
        if (_ambiente is { IsFaulted: false, IsCanceled: false } pronto) return pronto;
        // Uma vez por execução do app: opções diferentes na mesma pasta falham (0x8007139F) enquanto o navegador vive,
        // e trocar ao vivo abria corridas com a saída dele. Recriar depois de o navegador cair usa os mesmos argumentos.
        _argumentos ??= Argumentos(GpuNoNavegador);
        _perfil ??= Perfil(PastaDoNavegador ?? Path.Combine(PastaDeDados.Padrao().Caminho, "WebView2"), GpuNoNavegador);
        return _ambiente = CoreWebView2Environment.CreateAsync(null, _perfil, new CoreWebView2EnvironmentOptions(_argumentos));
    }
}