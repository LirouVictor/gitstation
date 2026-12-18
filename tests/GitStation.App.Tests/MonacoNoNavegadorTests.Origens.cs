using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Base_alinha_os_tres_lados_e_as_etiquetas_do_cherry_pick_independem_do_layout()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                var recebido = new CommitDoBlame("abcdef0123456789", "Teste", "", DateTimeOffset.UnixEpoch, "Correção", "a.txt");
                var anterior = recebido with { Hash = "1234567890abcdef", Resumo = "Contexto anterior" };
                painel.LigarOrigens((_, _) => Task.FromResult(new OrigensDoConflito([], [new(1, 5, anterior)])
                    { Base = [new(1, 4, anterior)], Recebido = recebido }));
                painel.Mostrar(ConflitoComInsercao());
                await EsperarAsync(() => painel.Pendentes == 1);

                painel.ChaveOrigens.IsChecked = true;
                await EsperarValorAsync(painel, "document.querySelectorAll('#diff .gs-origem-recebido').length", valor => valor == "1");
                await EsperarValorAsync(painel, "document.querySelectorAll('#diff .gs-origem-base').length", valor => valor == "2");
                await EsperarValorAsync(painel, "document.querySelectorAll('#diff .gs-origem-contorno-base').length", valor => valor == "2");
                painel.ChaveBase.IsChecked.Should().BeFalse();

                painel.ChaveBase.IsChecked = true;
                painel.ChaveBase.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                painel.ChaveOrigens.IsChecked.Should().BeTrue();
                var alinhadas = """
                    (() => {
                        const tops = [...document.getElementById('comparacao-base').children].map(p =>
                            [...p.querySelectorAll('.view-line')].find(l => l.textContent === 'marco')?.getBoundingClientRect().top);
                        return tops.length === 3 && tops[0] > 0 && tops.every(y => y === tops[0]);
                    })()
                    """;
                await EsperarValorAsync(painel, alinhadas, valor => valor == "true");
                await EsperarValorAsync(painel, "document.querySelectorAll('#comparacao-base .gs-origem-removido').length", valor => valor == "1");
                await EsperarValorAsync(painel, """
                    (() => {
                        const entrando = document.getElementById('comparacao-entrando');
                        const quadros = [...entrando.querySelectorAll('.gs-origem-contorno-base')];
                        const linhas = [...entrando.querySelectorAll('.view-line')];
                        if (quadros.length !== 2) return false;
                        const [inicio, fim, inserida] = ['marco', 'fim', 'NOVA'].map(texto =>
                            linhas.find(l => l.textContent === texto)?.querySelector('span span')?.getBoundingClientRect());
                        if (!inicio || !fim || !inserida) return false;
                        const quadro = quadros[1].getBoundingClientRect();
                        const estilo = getComputedStyle(quadros[1]);
                        const etiqueta = quadros[1].querySelector('.gs-origem-base').getBoundingClientRect();
                        return quadro.left <= etiqueta.left && quadro.right >= inicio.right && quadro.right >= fim.right
                            && quadro.top <= inicio.top && quadro.bottom >= fim.bottom && quadro.top >= inserida.bottom
                            && estilo.backgroundColor === 'rgba(0, 0, 0, 0)' && estilo.boxShadow.includes('1px');
                    })()
                    """, valor => valor == "true");
                await EsperarValorAsync(painel, "document.querySelectorAll('#comparacao-entrando .gs-origem-margem-recebido').length", valor => valor == "2");
                await EsperarValorAsync(painel, "document.querySelectorAll('#comparacao-origem .gs-origem-margem-removido').length", valor => valor == "1");
                (await painel.AvaliarAsync("""
                    ['recebido', 'removido'].every((tipo, i) => {
                        const fundo = seletor => getComputedStyle(document.querySelector(seletor)).backgroundColor;
                        const texto = fundo('#comparacao-base .gs-diff-' + (i ? 'removido' : 'adicionado'));
                        return fundo('#comparacao-base .gs-origem-margem-' + tipo) === texto && texto !== 'rgba(0, 0, 0, 0)';
                    })
                    """)).Should().Be("true");
                await PairarSobreLinhaAsync(painel, "#comparacao-base > div:nth-child(3)", "NOVA");
                await EsperarTextoDaOrigemAsync(painel, "abcdef012");
                painel.ChaveOrigens.IsChecked = false;
                painel.ChaveBase.IsChecked.Should().BeTrue();
                await EsperarValorAsync(painel, "document.querySelectorAll('#comparacao-base .gs-origem-recebido').length", valor => valor == "0");
                await EsperarValorAsync(painel, "document.querySelectorAll('#comparacao-base .gs-origem-contorno-base').length", valor => valor == "0");
                painel.Pendentes.Should().Be(1);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Divisorias_da_base_redimensionam_as_colunas_vizinhas_e_alinham_os_cabecalhos()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoComInsercao());
                await EsperarAsync(() => painel.Pendentes == 1);
                painel.ChaveBase.IsChecked = true;
                painel.ChaveBase.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var antes = await LargurasDaBaseAsync(painel);

                await ArrastarDivisoriaDaBaseAsync(painel, 0, 135);
                await EsperarAsync(() => painel.ColunaAtual.ActualWidth > antes[0] + 120);
                var arrastadas = await LargurasDaBaseAsync(painel);
                arrastadas[0].Should().BeApproximately(antes[0] + 135, 2);
                arrastadas[1].Should().BeApproximately(antes[1] - 135, 2);
                arrastadas[2].Should().BeApproximately(antes[2], 1);

                await painel.AvaliarAsync("""
                    document.querySelectorAll('.gs-divisoria-base')[1].dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', bubbles: true }))
                    """);
                await EsperarAsync(() => painel.ColunaBase.ActualWidth < arrastadas[1] - 20);
                var ajustadas = await LargurasDaBaseAsync(painel);
                ajustadas[0].Should().BeApproximately(arrastadas[0], 1);
                ajustadas[1].Should().BeApproximately(140, 1);
                painel.ColunaEntrando.ActualWidth.Should().BeApproximately(ajustadas[2], 2);
                painel.Pendentes.Should().Be(1);
            }
            finally { janela.Close(); }
        });
    }

    static async Task<double[]> LargurasDaBaseAsync(PainelConflitoMonaco painel)
    {
        var valores = await EsperarValorAsync(painel, """
            document.querySelector('.gs-divisoria-base').hasAttribute('aria-valuenow')
                && [...document.getElementById('comparacao-base').children].map(p => p.getBoundingClientRect().width)
            """, valor => valor.StartsWith('['));
        return JsonSerializer.Deserialize<double[]>(valores)!;
    }

    static async Task ArrastarDivisoriaDaBaseAsync(PainelConflitoMonaco painel, int divisor, int deslocamento)
    {
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        var posicao = JsonSerializer.Deserialize<double[]>(await painel.AvaliarAsync($$"""
            (() => {
                const r = document.querySelectorAll('.gs-divisoria-base')[{{divisor}}].getBoundingClientRect();
                return [r.left + r.width / 2, r.top + r.height / 2];
            })()
            """))!;
        Task Enviar(string type, double x, int buttons) => web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type, x, y = posicao[1], button = "left", buttons, clickCount = 1 }));
        await Enviar("mousePressed", posicao[0], 1);
        await Enviar("mouseMoved", posicao[0] + deslocamento, 1);
        await Enviar("mouseReleased", posicao[0] + deslocamento, 0);
    }

    static ArquivoEmConflito ConflitoComInsercao()
    {
        string[] atual = ["inicio", "MINHA", "marco", "fim"];
        string[] origem = ["inicio", "ANTIGA", "marco", "fim"];
        string[] entrando = ["inicio", "NOVA", "NOVA_2", "marco", "fim"];
        string[] saida = ["inicio", Marca + " atual", "MINHA", Meio + " base", "ANTIGA", Separa, "NOVA", "NOVA_2", Fecha + " commit", "marco", "fim"];
        return new("a.txt", atual, entrando, origem, JuncaoConflito.Ler(saida), FormatoArquivo.De("inicio\n"u8.ToArray()),
            new LadosConflito { Operacao = "cherry-pick" });
    }

    [Fact]
    public void Origens_e_paineis_do_conflito_podem_ser_alternados_independentemente()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                var pedidos = 0;
                painel.LigarOrigens((_, _) =>
                {
                    pedidos++;
                    var commit = new CommitDoBlame("abcdef0123456789", "Teste", "", DateTimeOffset.UnixEpoch, "Correção de teste", "a.txt");
                    var local = commit with { Hash = "1234567890abcdef", Resumo = "Ajuste no destino" };
                    return Task.FromResult(new OrigensDoConflito([new(2, 2, local)], [new(2, 2, commit)]));
                });
                painel.Mostrar(ConflitoDeDoisTrechos());
                await EsperarAsync(() => painel.Pendentes == 2);
                pedidos.Should().Be(0);
                painel.ChavePaineis.IsChecked.Should().BeTrue();
                painel.ChaveOrigens.IsChecked.Should().BeFalse();

                painel.ChaveOrigens.IsChecked = true;
                await EsperarAsync(() => painel.EstadoDasOrigens.Text ==
                    GitStation.App.Localizacao.Textos.Ler("ConflitoOrigensSobreALinha"));
                await PairarSobreLinhaAsync(painel, ".modified-in-monaco-diff-editor", "OUTRA");
                await EsperarTextoDaOrigemAsync(painel, "abcdef012");

                AlternarPaineis(painel, false);
                painel.ChaveOrigens.IsChecked.Should().BeTrue();
                painel.Cabecalhos.Visibility.Should().Be(Visibility.Collapsed);
                await EsperarValorAsync(painel, "document.body.classList.contains('conflito-so-resultado')", valor => valor == "true");
                await PairarSobreLinhaAsync(painel, "#resultado", "Conflito");
                await EsperarTextoDaOrigemAsync(painel, "Commits neste trecho");
                await EsperarTextoDaOrigemAsync(painel, "Ajuste no destino");
                await EsperarTextoDaOrigemAsync(painel, "Correção de teste");

                painel.ChaveOrigens.IsChecked = false;
                painel.ChavePaineis.IsChecked.Should().BeFalse();
                painel.ChaveOrigens.IsChecked.Should().BeFalse();
                pedidos.Should().Be(1);
                AlternarPaineis(painel, true);
                painel.ChaveOrigens.IsChecked.Should().BeFalse();
                painel.Cabecalhos.Visibility.Should().Be(Visibility.Visible);
                painel.Pendentes.Should().Be(2);
            }
            finally { janela.Close(); }
        });
    }

    static void AlternarPaineis(PainelConflitoMonaco painel, bool mostrar)
    {
        painel.ChavePaineis.IsChecked = mostrar;
        painel.ChavePaineis.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    static async Task PairarSobreLinhaAsync(PainelConflitoMonaco painel, string editor, string texto)
    {
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        var seletor = JsonSerializer.Serialize(editor + " .view-line");
        var conteudo = JsonSerializer.Serialize(texto);
        var localizar = $$"""
            (() => {
                const linha = [...document.querySelectorAll({{seletor}})].find(l => l.textContent.includes({{conteudo}}));
                const r = linha?.querySelector('span span')?.getBoundingClientRect();
                return r?.width > 0 ? [r.left + 3, r.top + r.height / 2] : null;
            })()
            """;
        var ponto = await EsperarValorAsync(painel, localizar, valor => valor != "null");
        var coordenadas = JsonSerializer.Deserialize<double[]>(ponto)!;
        await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type = "mouseMoved", x = coordenadas[0], y = coordenadas[1] }));
    }

    static Task<string> EsperarTextoDaOrigemAsync(PainelConflitoMonaco painel, string texto) => EsperarValorAsync(painel,
        $"[...document.querySelectorAll('.monaco-hover')].some(e => e.innerText.includes({JsonSerializer.Serialize(texto)}))", valor => valor == "true");

    static async Task<string> EsperarValorAsync(PainelConflitoMonaco painel, string script, Func<string, bool> condicao)
    {
        for (var tentativa = 0; tentativa < 100; tentativa++)
        {
            var valor = await painel.AvaliarAsync(script);
            if (condicao(valor)) return valor;
            await Task.Delay(50);
        }
        throw new TimeoutException($"A visualização não respondeu: {script}");
    }
}
