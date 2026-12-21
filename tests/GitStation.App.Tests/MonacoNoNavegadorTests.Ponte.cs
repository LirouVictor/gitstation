using System.Text.Json;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

// O JSON da ponte nos dois sentidos: o texto chega ao Monaco e volta igual, só a última carga recebe os blocos da
// libsvn_diff, e ignorar espaços e editar pedem os blocos de novo.
public sealed partial class MonacoNoNavegadorTests
{
    /// <summary>Aspas, barra, acentos, emoji na divisa do trecho de 8 KiB do TextoMonaco, HTML e controles.</summary>
    static readonly string TextoDificil =
        "class Revisão {\n" + new string('a', 8175) + "😀 \"café\" \\ \t'+' </script><b>&amp;</b>\u0001\u007f ção ☕\n}\n";

    [Fact]
    public void Mensagem_da_ponte_e_JSON_valido_e_devolve_os_mesmos_valores()
    {
        // Separadores de linha Unicode e NUL só aqui: o editor não precisa recebê-los para o JSON ser conferido.
        var texto = TextoDificil + "\u2028\u2029\0\r\nfim";
        var serializado = PonteMonaco.SerializarMensagem("mostrar", new
        {
            Carga = 7, Caminho = "pasta/<Revisão> & \"aspas\".cs", Antes = new TextoMonaco(ArquivoTexto.DeTexto(texto)), Depois = new TextoMonaco(null),
        });

        using var json = JsonDocument.Parse(serializado);
        json.RootElement.GetProperty("tipo").GetString().Should().Be("mostrar");
        var dados = json.RootElement.GetProperty("dados");
        dados.GetProperty("carga").GetInt32().Should().Be(7);
        dados.GetProperty("caminho").GetString().Should().Be("pasta/<Revisão> & \"aspas\".cs");
        dados.GetProperty("antes").GetString().Should().Be(texto);
        dados.GetProperty("depois").GetString().Should().BeEmpty();
    }

    [Fact]
    public void Pedido_de_blocos_e_reconhecido_e_lido_sem_a_thread_da_UI()
    {
        // O formato que o WebView2 entrega para o objeto do diff-svn.js: compacto e na ordem das propriedades.
        var json = JsonSerializer.Serialize(new
        {
            tipo = "calcularDiffSvn", pedido = 4, carga = 9, antes = new[] { "a", "\"b\" é", "" }, depois = new[] { "a", "c" }, ignorarEspacos = true,
        });
        PonteMonaco.EhPedidoDeBlocos(json).Should().BeTrue();
        var pedido = PainelMonaco.LerPedidoDeBlocos(json, 9)!;
        (pedido.Pedido, pedido.Carga, pedido.IgnorarEspacos).Should().Be((4, 9, true));
        pedido.Antes.Should().Equal("a", "\"b\" é", "");
        pedido.Depois.Should().Equal("a", "c");
        PainelMonaco.LerPedidoDeBlocos(json, 10).Should().BeNull("pedido de carga trocada não tem resposta");

        // Outro tipo (mesmo com o nome como prefixo), ou "tipo" fora do início, segue pelo caminho comum.
        PonteMonaco.EhPedidoDeBlocos("{\"tipo\":\"carregado\",\"carga\":1}").Should().BeFalse();
        PonteMonaco.EhPedidoDeBlocos("{\"pedido\":1,\"tipo\":\"calcularDiffSvn\"}").Should().BeFalse();
        PonteMonaco.EhPedidoDeBlocos("{\"tipo\":\"calcularDiffSvnX\"}").Should().BeFalse();

        // JSON inválido ou incompleto não derruba a ponte: sem resposta, o JS esgota o prazo e usa o diff do Monaco.
        PainelMonaco.LerPedidoDeBlocos("{\"tipo\":\"calcularDiffSvn\",", 1).Should().BeNull();
        PainelMonaco.LerPedidoDeBlocos("{\"tipo\":\"calcularDiffSvn\",\"pedido\":1}", 1).Should().BeNull();
        PainelMonaco.LerPedidoDeBlocos("{\"tipo\":\"calcularDiffSvn\",\"pedido\":\"1\",\"carga\":1,\"antes\":[],\"depois\":[],\"ignorarEspacos\":true}", 1).Should().BeNull();
        PainelMonaco.LerPedidoDeBlocos("{\"tipo\":\"calcularDiffSvn\",\"pedido\":1,\"carga\":1,\"antes\":{},\"depois\":[],\"ignorarEspacos\":true}", 1).Should().BeNull();
        PainelMonaco.LerPedidoDeBlocos("[]", 1).Should().BeNull();
    }

    [Fact]
    public void Troca_rapida_espacos_e_edicao_mantem_o_texto_e_os_blocos_da_ultima_carga()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            try
            {
                painel.ConfigurarEscopoLocal(EscopoDoDiff.AreaDeTrabalho);
                await painel.AvaliarAsync("""
                    window.ponteS11 = { calcular: 0, blocos: 0, mudancas: -1 };
                    (() => {
                      const w = window.chrome.webview;
                      const original = w.postMessage.bind(w);
                      w.postMessage = m => {
                        if (m.tipo === 'calcularDiffSvn') window.ponteS11.calcular++;
                        if (m.tipo === 'carregado') window.ponteS11.mudancas = m.mudancas.length;
                        return original(m);
                      };
                      w.addEventListener('message', e => { if (e.data.tipo === 'diffSvn') window.ponteS11.blocos++; });
                    })();
                    """);
                var outro = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("x\ny\n"), ArquivoTexto.DeTexto("x\nY\nz\n"));
                const string antes = "a\nb\nc\n    d\n";
                var depois = "a\n" + TextoDificil + "c\nd\n";
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(antes), ArquivoTexto.DeTexto(depois));

                // Três cargas no mesmo turno: só a última vale, e só ela recebe blocos do C#.
                painel.Mostrar(new ArquivoAlterado("um.txt", TipoAlteracao.Modificado), outro);
                painel.Mostrar(new ArquivoAlterado("dois.txt", TipoAlteracao.Modificado), outro);
                painel.Mostrar(new ArquivoAlterado("pasta/tres.txt", TipoAlteracao.Modificado), modelo);
                await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
                (await ContadoresAsync(painel)).Should().Be((1, 1));
                painel.Arquivo!.Caminho.Should().Be("pasta/tres.txt");
                (await painel.PedirTextoAsync()).Should().Be(depois);

                // Sem ignorar espaços, a indentação de "d" vira mudança: o JS pede os blocos de novo, na mesma carga.
                painel.ChaveEspacos.IsChecked = false;
                await EsperarContadoresAsync(painel, (2, 2));

                await DigitarNaDireitaAsync(painel, "x");
                await EsperarAsync(() => painel.Sujo);
                await EsperarContadoresAsync(painel, (3, 2));
                var editado = await painel.PedirTextoAsync();
                editado.Length.Should().Be(depois.Length + 1);
                editado.Replace("x", "", StringComparison.Ordinal).Should().Be(depois.Replace("x", "", StringComparison.Ordinal));
            }
            finally { janela.Close(); }
        });
    }

    static async Task<(int Blocos, int Mudancas)> ContadoresAsync(PainelMonaco painel)
    {
        using var json = JsonDocument.Parse(await painel.AvaliarAsync("window.ponteS11"));
        return (json.RootElement.GetProperty("blocos").GetInt32(), json.RootElement.GetProperty("mudancas").GetInt32());
    }

    static async Task EsperarContadoresAsync(PainelMonaco painel, (int Blocos, int Mudancas) esperado)
    {
        var limite = DateTime.UtcNow.AddSeconds(20);
        while (await ContadoresAsync(painel) != esperado)
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException($"Contadores {await ContadoresAsync(painel)}, esperado {esperado}.");
            await Task.Delay(50);
        }
    }

    /// <summary>Foco emulado (janela fora da tela), clique na primeira linha da direita e texto pelo DevTools.</summary>
    static async Task DigitarNaDireitaAsync(PainelMonaco painel, string texto)
    {
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", "{\"enabled\":true}");
        var ponto = JsonSerializer.Deserialize<double[]>(await painel.AvaliarAsync("""
            (() => {
              const r = document.querySelector('.modified-in-monaco-diff-editor .view-line').getBoundingClientRect();
              return [r.left + 4, r.top + r.height / 2];
            })()
            """))!;
        foreach (var tipo in new[] { "mousePressed", "mouseReleased" })
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                JsonSerializer.Serialize(new { type = tipo, button = "left", clickCount = 1, x = ponto[0], y = ponto[1] }));
        await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.insertText", JsonSerializer.Serialize(new { text = texto }));
    }
}
