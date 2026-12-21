using System.Text.Json;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

// O diff-svn.js só pede ao C# os blocos de um texto e uma opção que ainda não pediu nesta carga: voltar a opção de
// espaços, trocar para uma coluna e voltar, ou desfazer uma edição reaproveita os blocos já recebidos.
public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Mesmo_texto_e_mesma_opcao_reaproveitam_os_blocos_sem_novo_pedido()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            try
            {
                painel.ConfigurarEscopoLocal(EscopoDoDiff.AreaDeTrabalho);
                await painel.AvaliarAsync("""
                    window.reaproveitamento = { pedidos: 0, carregados: 0, mudancas: '' };
                    (() => {
                      const w = window.chrome.webview;
                      const original = w.postMessage.bind(w);
                      w.postMessage = m => {
                        if (m.tipo === 'calcularDiffSvn') window.reaproveitamento.pedidos++;
                        if (m.tipo === 'carregado') {
                          window.reaproveitamento.carregados++;
                          window.reaproveitamento.mudancas = JSON.stringify(m.mudancas);
                        }
                        return original(m);
                      };
                    })();
                    """);
                const string antes = "a\nb\nc\n    d\ne\n";
                const string depois = "a\nB\nc\nd\ne\nf\n";
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(antes), ArquivoTexto.DeTexto(depois));
                var inicial = await DepoisDeAsync(painel, () => painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo), 1);

                (await DepoisDeAsync(painel, () => painel.ChaveUmaColuna.IsChecked = true, 1)).Should().Be(inicial);
                (await DepoisDeAsync(painel, () => painel.ChaveUmaColuna.IsChecked = false, 1)).Should().Be(inicial);

                // Outra opção é outro pedido; voltar a ela não pede de novo.
                (await DepoisDeAsync(painel, () => painel.ChaveEspacos.IsChecked = false, 2))
                    .Should().NotBe(inicial, "sem ignorar espaços, a indentação de \"d\" vira mudança");
                (await DepoisDeAsync(painel, () => painel.ChaveEspacos.IsChecked = true, 2)).Should().Be(inicial);

                await DepoisDeAsync(painel, () => DigitarNaDireitaAsync(painel, "x"), 3);
                painel.Sujo.Should().BeTrue();
                (await DepoisDeAsync(painel, () => DesfazerNaDireitaAsync(painel), 3)).Should().Be(inicial);
                painel.Sujo.Should().BeFalse();
                (await painel.PedirTextoAsync()).Should().Be(depois);

                // Outra carga com o mesmo texto pede de novo: o reaproveitamento vale só dentro da carga.
                (await DepoisDeAsync(painel, () => painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo), 4))
                    .Should().Be(inicial);
            }
            finally { janela.Close(); }
        });
    }

    /// <summary>
    /// Faz a ação, espera um "carregado" novo e meio segundo sem outro (abrir manda dois), confere o total de pedidos de
    /// blocos até ali e devolve as mudanças do último "carregado".
    /// </summary>
    static Task<string> DepoisDeAsync(PainelMonaco painel, Action acao, int pedidos) => DepoisDeAsync(painel, () =>
    {
        acao();
        return Task.CompletedTask;
    }, pedidos);

    static async Task<string> DepoisDeAsync(PainelMonaco painel, Func<Task> acao, int pedidos)
    {
        var antes = (await ReaproveitamentoAsync(painel)).Carregados;
        await acao();
        var limite = DateTime.UtcNow.AddSeconds(20);
        var (carregados, ultimo) = (antes, DateTime.UtcNow);
        while (true)
        {
            var agora = await ReaproveitamentoAsync(painel);
            if (agora.Carregados != carregados) (carregados, ultimo) = (agora.Carregados, DateTime.UtcNow);
            else if (carregados > antes && DateTime.UtcNow - ultimo > TimeSpan.FromMilliseconds(500))
            {
                agora.Pedidos.Should().Be(pedidos);
                return agora.Mudancas;
            }
            if (DateTime.UtcNow > limite) throw new TimeoutException($"Carregados {agora.Carregados}, antes {antes}.");
            await Task.Delay(50);
        }
    }

    static async Task<(int Pedidos, int Carregados, string Mudancas)> ReaproveitamentoAsync(PainelMonaco painel)
    {
        using var json = JsonDocument.Parse(JsonSerializer.Deserialize<string>(await painel.AvaliarAsync("JSON.stringify(window.reaproveitamento)"))!);
        var r = json.RootElement;
        return (r.GetProperty("pedidos").GetInt32(), r.GetProperty("carregados").GetInt32(), r.GetProperty("mudancas").GetString()!);
    }

    /// <summary>Ctrl+Z com o foco no editor da direita (deixado lá pelo <see cref="DigitarNaDireitaAsync"/>).</summary>
    static async Task DesfazerNaDireitaAsync(PainelMonaco painel)
    {
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        const int ctrl = 2;
        foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                JsonSerializer.Serialize(new { type = tipo, modifiers = ctrl, key = "z", code = "KeyZ", windowsVirtualKeyCode = 90 }));
    }
}
