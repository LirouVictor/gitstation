using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Tema;
using GitStation.Core.Interacao;
using GitStation.Core.Localizacao;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Galeria;

/// <summary>
/// Galeria da paridade Git (modo <c>--galeria-principal</c>): o menu de contexto da grade e a decisão de conflito do merge/rebase,
/// com dados de exemplo e janelas fora da tela. Nenhum botão é clicado.
/// </summary>
public sealed class RoteiroDeParidadeGit(IServiceProvider servicos, IServicoDeTema tema, VerificacaoDeConflitoEDiff verificacao)
{
    public async Task<IReadOnlyList<string>> ExecutarAsync(JanelaPrincipal dono, string pasta)
    {
        var destino = Path.Combine(pasta, "paridade-git");
        Directory.CreateDirectory(destino);
        var resultado = new List<string>();
        foreach (var id in new[] { CatalogoDeTemas.IdEscuro, CatalogoDeTemas.IdClaro })
        {
            tema.Trocar(id, animar: false);
            var item = dono.GradeDeProjetos.Items.OfType<ItemDeProjeto>().First();
            var menu = dono.MenuDeExemplo(item);
            var (altura, temRolagem) = await CapturarMenuAsync(menu, Path.Combine(destino, $"menu-de-contexto-{id}.png"));
            var cabe = altura is > 0 and <= 768 && !temRolagem;
            resultado.Add($"{(cabe ? "ok" : "FALHOU")}: menu de contexto ({id}) mede {altura} px, limite 768 px, rolagem: {(temRolagem ? "sim" : "não")}");

            var janela = servicos.GetRequiredService<JanelaDeDecisaoDeConflito>();
            janela.Receber(new ConflitoDoGit("Merge", item.Projeto, $"Conflito no merge de develop em {item.Branch}", "M  src/Cliente.java\nUU src/Pedido.java\nUD pom.xml\nAA docs/nota.md\nR  docs/antigo.md -> docs/leia-me.md", "Ainda há arquivos em conflito. Resolva e faça git add antes de continuar.",
                Mensagens.Ler("MesclarContinuar"), Mensagens.Ler("MesclarAbortarESeguir"), Mensagens.Ler("MesclarAbortarTudo")));
            await CapturarAsync(janela, dono, Path.Combine(destino, $"decisao-de-conflito-{id}.png"));
            resultado.Add($"ok: decisão de conflito ({id}) capturada");
        }

        resultado.AddRange(await verificacao.ExecutarAsync(dono));
        return resultado;
    }

    // O menu abre de verdade, mas num ponto absoluto fora da tela (-12000), para a captura não aparecer nem tirar o foco.
    static async Task<(int Altura, bool TemRolagem)> CapturarMenuAsync(ContextMenu menu, string arquivo)
    {
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
        (menu.HorizontalOffset, menu.VerticalOffset) = (-12000, 0);
        menu.StaysOpen = true;
        menu.IsOpen = true;
        try
        {
            await Task.Delay(700);
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var altura = (int)Math.Ceiling(menu.ActualHeight * VisualTreeHelper.GetDpi(menu).DpiScaleY);
            var temRolagem = Visuais.Descendentes(menu).OfType<ScrollViewer>().Any(v => v.ScrollableHeight > 0);
            // O popup tem deslocamento para a sombra. Use coordenadas locais para capturar todos os itens.
            var visual = new DrawingVisual();
            using (var desenho = visual.RenderOpen())
                desenho.DrawRectangle(new VisualBrush(menu), null, new Rect(0, 0, menu.ActualWidth, menu.ActualHeight));
            Salvar(visual, new Size(menu.ActualWidth, menu.ActualHeight), VisualTreeHelper.GetDpi(menu), arquivo);
            return (altura, temRolagem);
        }
        finally { menu.IsOpen = false; }
    }

    static void Salvar(Visual visual, Size tamanho, DpiScale dpi, string arquivo)
    {
        var imagem = new RenderTargetBitmap((int)Math.Ceiling(tamanho.Width * dpi.DpiScaleX), (int)Math.Ceiling(tamanho.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var stream = File.Create(arquivo);
        png.Save(stream);
    }

    static async Task CapturarAsync(Window conteudo, Window dono, string arquivo)
    {
        var janela = conteudo;
        janela.Owner = dono;
        (janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation, janela.Left, janela.Top) = (false, false, WindowStartupLocation.Manual, -12000, 0);
        janela.Show();
        await Task.Delay(700);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var visual = (FrameworkElement)VisualTreeHelper.GetChild(janela, 0);
        Salvar(visual, visual.RenderSize, VisualTreeHelper.GetDpi(visual), arquivo);
        janela.Content = null;
        janela.Close();
    }
}
