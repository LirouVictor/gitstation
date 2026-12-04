using System.Text.Json;
using System.Windows;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.TestKit;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Menu_do_diff_local_registra_os_comandos_em_portugues()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            try
            {
                var antes = ArquivoTexto.DeTexto("cabecalho\nantigo\nfim\n");
                var depois = ArquivoTexto.DeTexto("cabecalho\nnovo\nfim\n");
                painel.Mostrar(new ArquivoAlterado("arquivo.txt", TipoAlteracao.Modificado), new ConstrutorDiff().Construir(antes, depois));
                var web = painel.Area.Children.OfType<WebView2>().Single();
                await ClicarAsync(web, painel.AvaliarAsync, "document.querySelectorAll('.modified-in-monaco-diff-editor .view-line')[1].querySelector('span span')", "right");
                var itens = JsonSerializer.Deserialize<string[]>(await painel.AvaliarAsync($$"""
                    {{RaizesDosMenus}}.flatMap(r => [...r.querySelectorAll('.context-view .action-label')].map(l => l.textContent.trim()))
                    """));
                itens.Should().Contain(["Recortar", "Copiar", "Colar", "Alterar todas as ocorrências"]);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Menu_do_diff_usa_a_revisao_e_o_caminho_do_lado_selecionado()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                var antes = ArquivoTexto.DeTexto("cabecalho\nremovido\nfim\n");
                var depois = ArquivoTexto.DeTexto("cabecalho\nadicionado\nfim\n");
                var modelo = new ConstrutorDiff().Construir(antes, depois) with { RevisaoEsquerda = "anterior", RevisaoDireita = "posterior" };
                var pedidos = new List<(string, string, IntervaloDeLinhas)>();
                painel.PediuHistoricoDeLinhas += (rev, caminho, linhas) => pedidos.Add((rev, caminho, linhas));
                painel.Mostrar(new ArquivoAlterado("novo.sql", TipoAlteracao.Renomeado, "antigo.sql"), modelo);
                var web = painel.Area.Children.OfType<WebView2>().Single();

                await SelecionarELerHistoricoAsync(web, painel.AvaliarAsync, ".original-in-monaco-diff-editor");
                await EsperarAsync(() => pedidos.Count == 1);
                pedidos[0].Should().Be(("anterior", "antigo.sql", new IntervaloDeLinhas(2, 2)));

                await SelecionarELerHistoricoAsync(web, painel.AvaliarAsync, ".modified-in-monaco-diff-editor");
                await EsperarAsync(() => pedidos.Count == 2);
                pedidos[1].Should().Be(("posterior", "novo.sql", new IntervaloDeLinhas(2, 2)));
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Menu_do_diff_local_abre_o_historico_da_base_commitada()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        const string caminho = "arquivo.txt";
        repo.Commitar(caminho, "cabecalho\nantigo\nfim\n", "base");
        var head = repo.Rodar("rev-parse", "HEAD");
        System.IO.File.WriteAllText(System.IO.Path.Combine(repo.Caminho, caminho), "cabecalho\nnovo\nfim\n");
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                var servico = new ServicoDiff(GitDeTeste.Criar());
                var arquivo = new ArquivoAlterado(caminho, TipoAlteracao.Modificado);
                painel.Configurar(servico, repo.Caminho);
                (string, string, IntervaloDeLinhas)? pedido = null;
                painel.PediuHistoricoDeLinhas += (revisao, nome, intervalo) => pedido = (revisao, nome, intervalo);
                painel.Mostrar(arquivo, (await servico.MontarLocalAsync(repo.Caminho, arquivo, EscopoDoDiff.Todas)).Valor);
                await SelecionarELerHistoricoAsync(painel.Area.Children.OfType<WebView2>().Single(), painel.AvaliarAsync, ".original-in-monaco-diff-editor");
                await EsperarAsync(() => pedido.HasValue);
                pedido.Should().Be((head, caminho, new IntervaloDeLinhas(2, 2)));
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Menu_da_previa_pede_as_linhas_selecionadas()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var painel = new PainelArquivoMonaco();
            var janela = new Window { Content = painel, Width = 1000, Height = 600, Left = -3000, ShowActivated = false, WindowStyle = WindowStyle.None };
            janela.Show();
            try
            {
                (await painel.IniciarAsync()).Should().BeTrue();
                IntervaloDeLinhas? pedido = null;
                painel.PediuHistoricoDeLinhas += intervalo => pedido = intervalo;
                painel.Mostrar("consulta.sql", "cabecalho\nSELECT nome\nfim\n");
                await SelecionarELerHistoricoAsync(painel.Area.Children.OfType<WebView2>().Single(), painel.AvaliarAsync, "#arquivo");
                await EsperarAsync(() => pedido.HasValue);
                pedido.Should().Be(new IntervaloDeLinhas(2, 2));
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Diff_do_historico_abre_no_trecho_removido_em_vez_da_primeira_mudanca()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                var contexto = string.Join('\n', Enumerable.Range(0, 50).Select(i => $"contexto {i}"));
                var antes = ArquivoTexto.DeTexto($"anterior\n{contexto}\nlinha removida\nfim\n");
                var depois = ArquivoTexto.DeTexto($"posterior\n{contexto}\nfim\n");
                var modelo = new ConstrutorDiff().Construir(antes, depois);
                var commit = new CommitDoArquivo("abc", "Ana", "", DateTimeOffset.Now, "Remove", "arquivo.txt", null, 'M', null, null);

                painel.Mostrar(new ArquivoAlterado(commit.Caminho, TipoAlteracao.Modificado), modelo, trecho: new(commit, 52, null));
                await EsperarAsync(() => painel.TextoFicha.Text == "Mudança 2 de 2");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Diff_em_ingles_carrega_os_rotulos_e_o_idioma_do_editor()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var anterior = System.Globalization.CultureInfo.CurrentUICulture;
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en");
            try
            {
                var (janela, painel) = await AbrirAsync(new PainelMonaco());
                using var tempo = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try
                {
                    const string conferiu = "document.documentElement.lang === 'en' && !globalThis._VSCODE_NLS_MESSAGES && " +
                        "document.getElementById('diff')?.getAttribute('aria-label') === 'File comparison'";
                    while (await painel.AvaliarAsync(conferiu) != "true") await Task.Delay(50, tempo.Token);
                }
                finally { janela.Close(); }
            }
            finally { System.Globalization.CultureInfo.CurrentUICulture = anterior; }
        });
    }

    static async Task SelecionarELerHistoricoAsync(WebView2 web, Func<string, Task<string>> avaliar, string editor)
    {
        var numero = $"[...document.querySelectorAll('{editor} .line-numbers')].find(l => l.textContent.trim() === '2')";
        var texto = $"document.querySelectorAll('{editor} .view-line')[1].querySelector('span span')";
        const string Menu = $$"""
            {{RaizesDosMenus}}.flatMap(r => [...r.querySelectorAll('.context-view .action-label')])
                .find(l => l.textContent.trim() === 'Ver histórico das linhas selecionadas' && l.offsetWidth > 0)
            """;
        for (var tentativa = 0; tentativa < 4; tentativa++)
        {
            await ClicarAsync(web, avaliar, numero, "left");
            await ClicarAsync(web, avaliar, texto, "right");
            for (var consulta = 0; consulta < 5; consulta++)
            {
                if (await avaliar($"Boolean({Menu})") == "true")
                {
                    // O Monaco ignora cliques nos primeiros 100 ms depois de montar o menu.
                    await Task.Delay(125);
                    await ClicarAsync(web, avaliar, Menu, "left");
                    return;
                }

                await Task.Delay(50);
            }
        }

        throw new InvalidOperationException($"O menu de histórico das linhas não abriu no editor {editor}.");
    }

    const string RaizesDosMenus = "[document, ...[...document.querySelectorAll('.shadow-root-host')].map(h => h.shadowRoot)].filter(Boolean)";

    static async Task ClicarAsync(WebView2 web, Func<string, Task<string>> avaliar, string elemento, string botao)
    {
        var localizar = $"(() => {{ const r = ({elemento})?.getBoundingClientRect(); return r?.width > 0 ? [r.left + 4, r.top + r.height / 2] : null; }})()";
        double[]? ponto = null;
        for (var i = 0; i < 100 && ponto is null; i++)
        {
            ponto = JsonSerializer.Deserialize<double[]>(await avaliar(localizar));
            if (ponto is null) await Task.Delay(50);
        }
        if (ponto is null) throw new InvalidOperationException($"Elemento indisponível: {elemento}");
        foreach (var tipo in new[] { "mousePressed", "mouseReleased" })
        {
            var json = JsonSerializer.Serialize(new { type = tipo, x = ponto[0], y = ponto[1], button = botao, clickCount = 1 });
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", json);
        }
    }
}
