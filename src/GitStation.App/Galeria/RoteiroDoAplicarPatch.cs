using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Modulos.Patch;
using GitStation.App.Modulos.Diff;
using GitStation.App.Tema;
using GitStation.Core.Operacoes.Patch;
using GitStation.Core.Projetos;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Galeria;

/// <summary>
/// Galeria do Aplicar patch (chamada pelo <c>--galeria-principal</c>): um repositório descartável em %TEMP% com um patch de
/// format-patch que tem arquivo que encaixa, arquivo em conflito (3 vias) e arquivo novo. Captura claro e escuro
/// (janela pelo RenderTargetBitmap, diff do Monaco pelo próprio WebView2). Nenhum botão é clicado.
/// </summary>
public sealed class RoteiroDoAplicarPatch(IServiceProvider servicos, IServicoDeTema tema)
{
    public async Task<IReadOnlyList<string>> ExecutarAsync(Window dono, string pasta)
    {
        var resultado = new List<string>();
        var raiz = Path.Combine(Path.GetTempPath(), "gsp" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var (repo, patch) = Preparar(raiz);
            foreach (var id in new[] { CatalogoDeTemas.IdClaro, CatalogoDeTemas.IdEscuro })
            {
                tema.Trocar(id, animar: false);
                var janela = servicos.GetRequiredService<JanelaAplicarPatch>();
                janela.Owner = dono;
                (janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation, janela.Left, janela.Top) = (false, false, WindowStartupLocation.Manual, -12000, 0);
                janela.Receber(new Projeto("loja-web", repo, []));
                janela.Show();
                janela.Carregar(patch, "frete-entrega.patch");
                await janela.AnalisarAsync();
                // O arquivo em conflito mostra melhor a prévia de 3 vias que o arquivo novo, primeiro da lista.
                janela.Arquivos.SelectedItem = janela.Arquivos.Items.OfType<LinhaDoArquivoDoPatch>().FirstOrDefault(l => l.Arquivo.Caminho == "src/Frete.java");
                await Esperar(2500);
                var previa = janela.Previa;
                resultado.Add(previa is { Modo: ModoDoPatch.TresVias, Arquivos.Count: 3, PodeAplicar: true }
                    ? $"ok: aplicar patch ({id}) lista 3 arquivos e encaixa em 3 vias"
                    : $"FALHOU: aplicar patch ({id}) prévia inesperada: {previa?.Modo} {previa?.Arquivos.Count} {previa?.Impedimento}");
                await SalvarAsync(janela, Path.Combine(pasta, $"aplicar-patch-{id}.png"));
                janela.Close();
            }
            var frete = File.ReadAllText(Path.Combine(repo, "src/Frete.java"));
            Escrever(repo, "src/Frete.java", frete.Replace("return Math.max(peso * 1.25, 9.90);",
                "double taxa = entregaFracionada ? 1.10 : 1.25;\n        return Math.max(peso * taxa, 9.90);", StringComparison.Ordinal)
                .ReplaceLineEndings(Environment.NewLine));
            foreach (var id in new[] { CatalogoDeTemas.IdClaro, CatalogoDeTemas.IdEscuro })
            {
                tema.Trocar(id, animar: false);
                var diff = servicos.GetRequiredService<JanelaDiff.Fabrica>().Criar(repo, "src/Frete.java");
                diff.Owner = dono;
                diff.ShowActivated = diff.ShowInTaskbar = false;
                diff.Show();
                await Esperar(3500);
                await SalvarAsync(diff, Path.Combine(pasta, $"diff-{id}.png"));
                diff.Close();
            }
        }
        catch (Exception ex)
        {
            resultado.Add($"FALHOU: aplicar patch: exceção {ex}");
        }
        finally
        {
            Apagar(raiz);
        }
        return resultado;
    }

    static (string Repo, byte[] Patch) Preparar(string raiz)
    {
        var repo = Path.Combine(raiz, "loja-web");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "-q", "-b", "main");
        Git(repo, "config", "user.email", "ana@exemplo.com.br");
        Git(repo, "config", "user.name", "Ana Souza");
        Git(repo, "config", "commit.gpgsign", "false");
        Escrever(repo, "src/Pedido.java", Classe("Pedido", "total", "itens.stream().mapToDouble(Item::valor).sum()"));
        Escrever(repo, "src/Frete.java", Classe("Frete", "calcular", "peso * 1.25"));
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Base");

        Git(repo, "checkout", "-q", "-b", "feature/VENDAS-24350");
        Escrever(repo, "src/Pedido.java", Classe("Pedido", "total", "itens.stream().mapToDouble(Item::valor).sum() + frete.calcular()"));
        Escrever(repo, "src/Frete.java", Classe("Frete", "calcular", "entregaFracionada ? peso * 1.10 : peso * 1.25"));
        Escrever(repo, "docs/frete.md", "# Frete\n\nA entrega fracionada tem desconto de 15%.\n");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "VENDAS-24350 Ajusta o cálculo do frete para entrega fracionada");
        var patch = Encoding.UTF8.GetBytes(Git(repo, "format-patch", "-1", "--stdout") + "\n");

        Git(repo, "checkout", "-q", "main");
        Escrever(repo, "src/Frete.java", Classe("Frete", "calcular", "Math.max(peso * 1.25, 9.90)"));
        Git(repo, "commit", "-q", "-am", "Frete mínimo");
        return (repo, patch);
    }

    static string Classe(string nome, string metodo, string corpo) =>
        $"package loja;\n\npublic class {nome} {{\n    double peso;\n    boolean entregaFracionada;\n\n    public double {metodo}() {{\n        return {corpo};\n    }}\n}}\n";

    static void Escrever(string repo, string arquivo, string conteudo)
    {
        var caminho = Path.Combine(repo, arquivo);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllText(caminho, conteudo);
    }

    static string Git(string pasta, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GIT_EDITOR"] = "true";
        info.StandardOutputEncoding = Encoding.UTF8;
        using var p = Process.Start(info)!;
        var saida = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        return saida.TrimEnd();
    }

    static void Apagar(string raiz)
    {
        try
        {
            foreach (var f in new DirectoryInfo(raiz).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)) f.Attributes = FileAttributes.Normal;
            Directory.Delete(raiz, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            // pasta temporária: sobra de lixo em %TEMP% não afeta nada
        }
    }

    // O RenderTargetBitmap deixa o WebView2 (Monaco) em branco e a janela fora da tela não é composta pelo DWM, então o
    // diff entra por cima com a imagem que o próprio WebView2 gera (CapturePreviewAsync), na posição do controle.
    static async Task SalvarAsync(Window janela, string arquivo)
    {
        var raiz = (FrameworkElement)VisualTreeHelper.GetChild(janela, 0);
        var dpi = VisualTreeHelper.GetDpi(raiz);
        var (largura, altura) = ((int)Math.Ceiling(raiz.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(raiz.ActualHeight * dpi.DpiScaleY));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(raiz), null, new Rect(0, 0, raiz.ActualWidth, raiz.ActualHeight));
            foreach (var web in Descendentes<WebView2>(raiz).Where(w => w.IsVisible && w.CoreWebView2 != null))
            {
                using var png = new MemoryStream();
                await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, png);
                png.Position = 0;
                var imagem = BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var origem = web.TransformToAncestor(raiz).Transform(new Point(0, 0));
                dc.DrawImage(imagem, new Rect(origem, new Size(web.ActualWidth, web.ActualHeight)));
            }
        }
        var bitmap = new RenderTargetBitmap(largura, altura, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var codificador = new PngBitmapEncoder();
        codificador.Frames.Add(BitmapFrame.Create(bitmap));
        using var saida = File.Create(arquivo);
        codificador.Save(saida);
    }

    static IEnumerable<T> Descendentes<T>(DependencyObject pai) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(pai); i++)
        {
            var filho = VisualTreeHelper.GetChild(pai, i);
            if (filho is T alvo) yield return alvo;
            foreach (var neto in Descendentes<T>(filho)) yield return neto;
        }
    }

    static async Task Esperar(int ms)
    {
        await Task.Delay(ms);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
