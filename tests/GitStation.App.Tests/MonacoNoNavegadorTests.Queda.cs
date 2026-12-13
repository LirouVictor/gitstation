using System.Reflection;
using System.Windows;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

// Queda do editor sem derrubar o navegador de verdade (ele é dividido com os outros testes): a ponte para como no
// ProcessFailed. O JS fica ocupado para o pedido de texto ficar em andamento na hora da queda.
public sealed partial class MonacoNoNavegadorTests
{
    const string Ocupar = "setTimeout(() => { const t = Date.now(); while (Date.now() - t < 3000) {} }, 0); 0";

    static PonteMonaco PonteDe(object painel) =>
        (PonteMonaco)painel.GetType().GetField("_ponte", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(painel)!;

    [Fact]
    public void Queda_do_editor_encerra_os_pedidos_de_texto_do_diff_e_recusa_os_seguintes()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            try
            {
                painel.ConfigurarEscopoLocal(EscopoDoDiff.AreaDeTrabalho);
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\nb\n"), ArquivoTexto.DeTexto("a\nB\n"));
                painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo);
                await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
                await painel.AvaliarAsync(Ocupar);

                // Dois pedidos sobrepostos (Ctrl+S e botão): a queda encerra os dois, não só o último.
                var primeiro = painel.PedirTextoAsync();
                var segundo = painel.PedirTextoAsync();
                PonteDe(painel).Parar();

                await FluentActions.Awaiting(() => primeiro.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
                await FluentActions.Awaiting(() => segundo.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
                await FluentActions.Awaiting(painel.PedirTextoAsync).Should().ThrowAsync<EditorParouException>();
                painel.Estado.Text.Should().Be(Textos.Ler("DiffEditorParou"));
                painel.Area.Children.OfType<WebView2>().Single().Visibility.Should().Be(Visibility.Hidden);

                // Minimizar e restaurar depois da queda não toca o CoreWebView2 (morto, ele lançaria no callback).
                janela.WindowState = WindowState.Minimized;
                janela.WindowState = WindowState.Normal;
                (await painel.AvaliarAsync("1")).Should().Be("null");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Falha_ao_falar_com_o_WebView2_antes_do_ProcessFailed_para_o_editor_e_encerra_o_pedido()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            try
            {
                painel.ConfigurarEscopoLocal(EscopoDoDiff.AreaDeTrabalho);
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\nb\n"), ArquivoTexto.DeTexto("a\nB\n"));
                painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo);
                await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");

                // O controle morre por baixo da ponte, sem ProcessFailed nem Parar(): o próximo envio é que descobre.
                painel.Area.Children.OfType<WebView2>().Single().Dispose();
                var pedido = painel.PedirTextoAsync();

                await FluentActions.Awaiting(() => pedido.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
                PonteDe(painel).Parou.Should().BeTrue();
                painel.Estado.Text.Should().Be(Textos.Ler("DiffEditorParou"));
                janela.WindowState = WindowState.Minimized;
                janela.WindowState = WindowState.Normal;
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Fechar_o_painel_encerra_o_pedido_de_texto_pendente()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoDeDoisTrechos());
                await EsperarAsync(() => painel.Pendentes == 2);
                await painel.AvaliarAsync(Ocupar);

                var pedido = painel.LinhasDoResultadoAsync();
                PonteDe(painel).Fechar();

                await FluentActions.Awaiting(() => pedido.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Queda_do_editor_encerra_os_pedidos_do_resultado_do_conflito_e_recusa_os_seguintes()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoDeDoisTrechos());
                await EsperarAsync(() => painel.Pendentes == 2);
                await painel.AvaliarAsync(Ocupar);

                var primeiro = painel.LinhasDoResultadoAsync();
                var segundo = painel.LinhasDoResultadoAsync();
                PonteDe(painel).Parar();

                await FluentActions.Awaiting(() => primeiro.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
                await FluentActions.Awaiting(() => segundo.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<EditorParouException>();
                await FluentActions.Awaiting(painel.LinhasDoResultadoAsync).Should().ThrowAsync<EditorParouException>();
            }
            finally { janela.Close(); }
        });
    }
}
