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
    static Task<CoreWebView2Environment>? _ambiente;

    /// <summary>Testes usam uma pasta própria, para não dividir o navegador com o GitStation aberto na máquina.</summary>
    internal static string? PastaDoNavegador { get; set; }

    internal static string Pasta => Path.Combine(AppContext.BaseDirectory, "Monaco");

    internal static bool ArquivosPresentes => File.Exists(Path.Combine(Pasta, "index.html"));

    /// <summary>Versão do WebView2 Runtime instalada, ou nulo se não houver (aí o diff clássico assume).</summary>
    internal static string? VersaoDoRuntime()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { return null; }
    }

    internal static Task<CoreWebView2Environment> ObterAsync()
    {
        if (_ambiente is { IsFaulted: false, IsCanceled: false } pronto) return pronto;
        var dados = PastaDoNavegador ?? Path.Combine(PastaDeDados.Padrao().Caminho, "WebView2");
        // Sem navegação, preenchimento automático nem SmartScreen: o conteúdo é só o diff local.
        var opcoes = new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-features=msSmartScreenProtection");
        return _ambiente = CoreWebView2Environment.CreateAsync(null, dados, opcoes);
    }
}
