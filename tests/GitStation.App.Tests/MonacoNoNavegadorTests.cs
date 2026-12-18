using System.IO;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using GitStation.TestKit;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

/// <summary>
/// O Monaco de verdade, num WebView2 fora da tela: a ponte C# ↔ JS e a lógica do diff.js e do conflito.js.
/// Sem WebView2 Runtime na máquina, os testes não têm o que exercitar e passam sem fazer nada.
/// </summary>
public sealed partial class MonacoNoNavegadorTests
{
    static readonly string Marca = new('<', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Meio = new('|', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Separa = new('=', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Fecha = new('>', JuncaoConflito.TamanhoDoMarcador);

    static bool SemNavegador() => !AmbienteMonaco.ArquivosPresentes || AmbienteMonaco.VersaoDoRuntime() is null;

    [Fact]
    public void Alteracoes_do_commit_abre_diff_de_leitura_e_mantem_o_resultado_disponivel()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                var conflito = ConflitoDeDoisTrechos();
                painel.Mostrar(conflito);
                painel.BotaoAlteracoesDoCommit.Visibility.Should().Be(Visibility.Collapsed);
                painel.Mostrar(conflito with
                {
                    Lados = conflito.Lados with { Operacao = "cherry-pick" },
                    AlteracoesDoCommit = new(ArquivoTexto.DeTexto("linha removida\n"), ArquivoTexto.DeTexto("linha nova\n")),
                });
                await EsperarAsync(() => painel.Pendentes == 2);
                var antes = await painel.LinhasDoResultadoAsync();

                painel.BotaoAlteracoesDoCommit.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

                var consulta = janela.OwnedWindows.OfType<JanelaAlteracoesDoCommit>().Should().ContainSingle().Which;
                await EsperarAsync(() => consulta.Diff.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
                consulta.Diff.CabecalhoEsq.Text.Should().StartWith("Base do cherry-pick");
                consulta.Diff.CabecalhoDir.Text.Should().StartWith("Commit recebido");
                consulta.Diff.PermiteEditar.Should().BeFalse();
                (await painel.LinhasDoResultadoAsync()).Should().Equal(antes);
                ServicoDeJanelas.Alcancavel(janela).Should().BeTrue();
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Divisoria_do_conflito_redimensiona_o_resultado_e_preserva_o_texto()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoDeDoisTrechos());
                await EsperarAsync(() => painel.Pendentes == 2);
                painel.Escolher("entrando");
                await EsperarAsync(() => painel.Pendentes == 1);
                var antes = await painel.LinhasDoResultadoAsync();
                const string altura = "document.getElementById('resultado').getBoundingClientRect().height";
                var inicial = double.Parse(await painel.AvaliarAsync(altura), CultureInfo.InvariantCulture);
                var maior = await painel.AvaliarAsync("""
                    document.getElementById('divisoria-conflito').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp' }));
                    document.getElementById('resultado').getBoundingClientRect().height;
                    """);
                var ampliada = double.Parse(maior, CultureInfo.InvariantCulture);
                ampliada.Should().BeGreaterThan(inicial);
                await ArrastarDivisoriaAsync(painel);
                double.Parse(await painel.AvaliarAsync(altura), CultureInfo.InvariantCulture).Should().BeLessThan(ampliada);
                (await painel.LinhasDoResultadoAsync()).Should().Equal(antes);
            }
            finally { janela.Close(); }
        });
    }

    static async Task ArrastarDivisoriaAsync(PainelConflitoMonaco painel)
    {
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        var topo = await painel.AvaliarAsync("document.getElementById('divisoria-conflito').getBoundingClientRect().top");
        var y = double.Parse(topo, CultureInfo.InvariantCulture) + 12;
        (await painel.AvaliarAsync($"Boolean(document.elementFromPoint(100, {y.ToString(CultureInfo.InvariantCulture)})?.closest('#divisoria-conflito'))"))
            .Should().Be("true");
        Task Enviar(string tipo, double linha, int botoes) => web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type = tipo, x = 100, y = linha, button = tipo == "mouseMoved" ? "none" : "left", buttons = botoes, clickCount = 1 }));
        await Enviar("mousePressed", y, 1);
        await Enviar("mouseMoved", y + 60, 1);
        await Enviar("mouseReleased", y + 60, 0);
    }

    [Fact]
    public void Fechar_conflito_abre_confirmacao_na_janela_certa_e_aceita_as_duas_respostas()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("pedido.txt", "original\n", "base");
        repo.Rodar("switch", "-c", "ajuste");
        repo.Commitar("pedido.txt", "entrando\n", "ajuste");
        repo.Rodar("switch", "main");
        repo.Commitar("pedido.txt", "atual\n", "main");
        var cherryPick = () => repo.Rodar("cherry-pick", "ajuste");
        cherryPick.Should().Throw<InvalidOperationException>();

        Rodar(async () =>
        {
            var servico = new ServicoConflito(GitDeTeste.Criar());
            var janela = new JanelaConflito.Fabrica(servico).Criar(repo.Caminho);
            PosicionarParaTeste(janela);
            janela.Show();
            try
            {
                var painel = janela.Monaco;
                await EsperarAsync(() => painel.Pendentes == 1);
                painel.Escolher("entrando");
                await EsperarAsync(() => painel.TemAlteracao);
                await ResponderAoFecharAsync(janela, "Não");
                janela.IsVisible.Should().BeTrue();
                painel.TemAlteracao.Should().BeTrue();
                await ResponderAoFecharAsync(janela, "Sim");
                await EsperarAsync(() => !janela.IsVisible);
                (await servico.ListarAsync(repo.Caminho)).Valor.Should().ContainSingle();
            }
            finally
            {
                if (janela.IsVisible)
                {
                    janela.Monaco.Mostrar(ConflitoDeDoisTrechos());
                    janela.Close();
                }
            }
        });
    }

    static async Task ResponderAoFecharAsync(Window janela, string resposta)
    {
        Window? Caixa() => Application.Current.Windows.OfType<Wpf.Ui.Controls.MessageBox>().FirstOrDefault(w => w.Owner == janela && w.IsVisible);

        janela.Close();
        janela.Close();
        await EsperarAsync(() => Caixa() is not null);
        var caixa = Caixa()!;
        var botao = Visuais.Descendentes(caixa).OfType<Button>().Single(b => Equals(b.Content, resposta));
        var invocacao = (IInvokeProvider)new ButtonAutomationPeer(botao).GetPattern(PatternInterface.Invoke);
        invocacao.Invoke();
        await EsperarAsync(() => Caixa() is null);
    }

    [Fact]
    public void Apos_descartar_ultimo_arquivo_a_janela_limpa_e_oculta_o_editor()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("pedido.txt", "original\n", "base");
        File.WriteAllText(Path.Combine(repo.Caminho, "pedido.txt"), "alterado\n");
        Rodar(async () =>
        {
            var servico = new ServicoDiff(GitDeTeste.Criar());
            var janela = new JanelaDiff.Fabrica(servico).Criar(repo.Caminho, "pedido.txt");
            PosicionarParaTeste(janela);
            janela.Show();
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo is not null);
                (await janela.Monaco.PedirTextoAsync()).Should().Contain("alterado");
                var arquivo = janela.ListaDeArquivos.Selecionado!;
                (await servico.DescartarAsync(repo.Caminho, arquivo)).EhOk.Should().BeTrue();
                await janela.RecarregarAsync();
                janela.ListaDeArquivos.Total.Should().Be(0);
                janela.Previa.Mensagem.Should().Be("Nenhum arquivo alterado neste escopo.");
                janela.Monaco.Arquivo.Should().BeNull();
                janela.Monaco.Visibility.Should().Be(Visibility.Collapsed);
                Visuais.Descendentes(janela.Monaco).OfType<WebView2>().Single().Visibility.Should().Be(Visibility.Hidden);
                (await janela.Monaco.PedirTextoAsync()).Should().BeEmpty();
            }
            finally { janela.Close(); }
        });
    }

    static void PosicionarParaTeste(Window janela)
    {
        janela.WindowStartupLocation = WindowStartupLocation.Manual;
        janela.Left = -3000;
        janela.ShowActivated = janela.ShowInTaskbar = false;
    }

    [Fact]
    public void Mensagens_de_conflito_antes_de_criar_o_diff_nao_lancam_erro()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                await painel.AvaliarAsync("""
                    window.errosDaPonte = [];
                    window.mensagensDaPonte = [];
                    window.addEventListener('error', e => window.errosDaPonte.push(e.message));
                    window.chrome.webview.addEventListener('message', e => window.mensagensDaPonte.push(e.data.tipo));
                    """);
                (await painel.AvaliarAsync("document.querySelector('.monaco-diff-editor') === null")).Should().Be("true");
                var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
                string[] tipos = ["desfazer", "refazer", "escolher", "salvo"];
                foreach (var tipo in tipos)
                    web.CoreWebView2.PostWebMessageAsJson(PonteMonaco.SerializarMensagem(tipo, new { escolha = "atual" }));

                for (var i = 0; i < 100; i++)
                {
                    var recebidas = JsonSerializer.Deserialize<string[]>(await painel.AvaliarAsync("window.mensagensDaPonte"))!;
                    if (tipos.All(recebidas.Contains))
                    {
                        (await painel.AvaliarAsync("window.errosDaPonte")).Should().Be("[]");
                        return;
                    }

                    await Task.Delay(50);
                }

                throw new TimeoutException("A ponte do Monaco não recebeu todas as mensagens.");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Conflito_escolhe_troca_desfaz_e_refaz_por_conflito()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            painel.Mostrar(ConflitoDeDoisTrechos());
            await EsperarAsync(() => painel.TextoFicha.Text.StartsWith("Conflito 1 de 2", StringComparison.Ordinal));
            painel.Pendentes.Should().Be(2);

            painel.Escolher("entrando");
            await EsperarAsync(() => painel.Pendentes == 1 && !painel.BotaoEntrando.IsEnabled);
            (await painel.LinhasDoResultadoAsync()).Should().Contain("OUTRA 2").And.NotContain("MAIN 2");

            painel.Escolher("atual");
            await EsperarAsync(() => !painel.BotaoAtual.IsEnabled);
            (await painel.LinhasDoResultadoAsync()).Should().Contain("MAIN 2").And.NotContain("OUTRA 2");
            painel.Pendentes.Should().Be(1, "trocar a escolha não mexe nos outros conflitos");

            painel.Desfazer();
            await EsperarAsync(() => !painel.BotaoEntrando.IsEnabled);
            painel.Desfazer();
            await EsperarAsync(() => painel.Pendentes == 2);
            painel.Refazer();
            await EsperarAsync(() => painel.Pendentes == 1 && !painel.BotaoEntrando.IsEnabled);

            painel.Escolher("atualDepois");
            await EsperarAsync(() => painel.MenuDois.IsEnabled == false);
            var linhas = await painel.LinhasDoResultadoAsync();
            linhas.Should().ContainInOrder("MAIN 2", "OUTRA 2");
            painel.TemAlteracao.Should().BeTrue();
            janela.Close();
        });
    }

    [Fact]
    public void Diff_calcula_as_mudancas_e_devolve_o_texto_editado()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            await painel.AvaliarAsync("""
                window.blocosSvn = null;
                window.chrome.webview.addEventListener('message', e => {
                    if (e.data.tipo === 'diffSvn') window.blocosSvn = e.data.dados.blocos;
                });
                """);
            var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\nb\nc\nd\n"), ArquivoTexto.DeTexto("a\nB\nc\nd\nE\n"));
            painel.Mostrar(new ArquivoAlterado("pasta/a.txt", TipoAlteracao.Modificado), modelo);
            await EsperarAsync(() => painel.TextoFicha.Text is "2 mudanças" or "Mudança 1 de 2");
            using var blocos = JsonDocument.Parse(await painel.AvaliarAsync("window.blocosSvn"));
            blocos.RootElement.EnumerateArray().Select(b => (b.GetProperty("aIni").GetInt32(), b.GetProperty("bLen").GetInt32()))
                .Should().Equal((1, 1), (4, 1));
            painel.Sujo.Should().BeFalse();
            janela.Close();
        });
    }

    [Fact]
    public void Diff_tem_um_so_scroll_fino_e_realca_tipos_metodos_constantes_e_chaves_de_json()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            var linhas = string.Concat(Enumerable.Range(0, 200).Select(i => $"    int campo{i} = {i};\n"));
            const string Classe = "class Pedido {\n    static final int LIMITE_DE_ITENS = 50;\n    String nome() { return total(); }\n";
            // Uma mudança a cada 4 linhas: nada a recolher, e o diff fica mais alto que a janela.
            var mudadas = string.Concat(Enumerable.Range(0, 200).Select(i => i % 4 == 0 ? $"    long campo{i} = {i};\n" : $"    int campo{i} = {i};\n"));
            var java = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(Classe + linhas + "}\n"), ArquivoTexto.DeTexto(Classe + mudadas + "}\n"));
            painel.Mostrar(new ArquivoAlterado("Pedido.java", TipoAlteracao.Modificado), java);
            await EsperarAsync(() => painel.TextoFicha.Text.StartsWith("Mudança 1 de", StringComparison.Ordinal));
            await Task.Delay(300);

            (await Avaliar(painel, "document.querySelector('.diffOverview').offsetWidth")).Should().Be("10", "régua fina de 5 + 5 px");
            (await Avaliar(painel, "[...document.querySelectorAll('.scrollbar.vertical')].filter(e => e.offsetWidth > 0 && getComputedStyle(e).visibility !== 'hidden').length"))
                .Should().Be("0", "os editores escondem a barra própria; a régua é a barra de rolagem");
            var cores = await Avaliar(painel, CoresDe("String", "LIMITE_DE_ITENS", "total", "class", "50"));
            cores.Split('|').Should().OnlyHaveUniqueItems($"tipo, método, constante, palavra-chave e número com cores próprias: {cores}");

            var topo = await Avaliar(painel, "document.querySelector('.diffViewport').style.top");
            await Avaliar(painel, "(() => { const r = document.querySelector('.diffOverview').getBoundingClientRect(); " +
                "document.querySelector('.diffOverview').dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0, pointerId: 1, clientX: r.left + 5, clientY: r.bottom - 5, pageX: r.left + 5, pageY: r.bottom - 5 })); return 1; })()");
            await Task.Delay(300);
            (await Avaliar(painel, "document.querySelector('.diffViewport').style.top")).Should().NotBe(topo, "clicar na régua rola o diff");

            var json = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("{\n  \"porta\": 8080,\n  \"nome\": \"loja\"\n}\n"),
                ArquivoTexto.DeTexto("{\n  \"porta\": 9090,\n  \"nome\": \"loja\"\n}\n"));
            painel.Mostrar(new ArquivoAlterado("config.json", TipoAlteracao.Modificado), json);
            await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
            await Task.Delay(300);
            var chaveEValor = await Avaliar(painel, CoresDe("\"nome\"", "\"loja\""));
            chaveEValor.Split('|').Should().OnlyHaveUniqueItems($"JSON com realce: chave e valor em cores diferentes ({chaveEValor})");
            janela.Close();
        });
    }

    /// <summary>Script que devolve a cor de cada palavra no lado direito do diff, separadas por "|".</summary>
    static string CoresDe(params string[] palavras) =>
        "(() => { const spans = [...document.querySelectorAll('.modified-in-monaco-diff-editor .view-line span span')]; " +
        $"return {System.Text.Json.JsonSerializer.Serialize(palavras)}.map(p => {{ const s = spans.find(x => x.textContent.trim() === p); " +
        "return s ? getComputedStyle(s).color : 'faltou ' + p; }).join('|'); })()";

    static async Task<string> Avaliar(PainelMonaco painel, string script)
    {
        var json = await painel.AvaliarAsync(script);
        return json.StartsWith('"') ? System.Text.Json.JsonSerializer.Deserialize<string>(json)! : json;
    }

    [Fact]
    public void Diff_de_arquivo_crlf_devolve_o_texto_com_crlf_para_gravar()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco { PermiteEditar = true });
            painel.ConfigurarEscopoLocal(EscopoDoDiff.AreaDeTrabalho);
            var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\r\nb\r\n"), ArquivoTexto.DeTexto("a\r\nB\r\n"));
            painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo);
            await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
            (await painel.PedirTextoAsync()).Should().Be("a\r\nB\r\n");
            janela.Close();
        });
    }

    static void Rodar(Func<Task> corpo)
    {
        AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(corpo);
    }

    static async Task<(Window, T)> AbrirAsync<T>(T painel) where T : FrameworkElement
    {
        var janela = new Window { Content = painel, Width = 1200, Height = 800, Left = -3000, Top = 0, ShowActivated = false, WindowStyle = WindowStyle.None };
        janela.Show();
        var iniciou = painel switch
        {
            PainelConflitoMonaco c => await c.IniciarAsync(),
            PainelMonaco d => await d.IniciarAsync(),
            _ => false,
        };
        iniciou.Should().BeTrue("o WebView2 Runtime existe nesta máquina");
        return (janela, painel);
    }

    static async Task EsperarAsync(Func<bool> condicao, int milissegundos = 20000)
    {
        var limite = DateTime.UtcNow.AddMilliseconds(milissegundos);
        while (!condicao())
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException("O Monaco não chegou ao estado esperado.");
            await Task.Delay(50);
        }
    }

    /// <summary>Dois conflitos, nas linhas 2 e 5, como o <c>git merge-file</c> devolve.</summary>
    static ArquivoEmConflito ConflitoDeDoisTrechos()
    {
        string[] atual = ["a", "MAIN 2", "c", "d", "MAIN 5", "f"];
        string[] entrando = ["a", "OUTRA 2", "c", "d", "OUTRA 5", "f"];
        string[] origem = ["a", "b", "c", "d", "e", "f"];
        string[] saida =
        [
            "a", Marca + " atual", "MAIN 2", Meio + " base", "b", Separa, "OUTRA 2", Fecha + " outra",
            "c", "d", Marca + " atual", "MAIN 5", Meio + " base", "e", Separa, "OUTRA 5", Fecha + " outra", "f",
        ];
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n', atual) + "\n");
        return new ArquivoEmConflito("a.txt", atual, entrando, origem, JuncaoConflito.Ler(saida), FormatoArquivo.De(bytes), new LadosConflito());
    }
}
