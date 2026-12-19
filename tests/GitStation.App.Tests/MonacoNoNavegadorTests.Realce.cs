using System.Text;
using System.Text.Json;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Diff_move_o_contorno_e_o_marcador_entre_mudancas()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\nantes\nc\nd\ne\nantigo\ng\n"),
                    ArquivoTexto.DeTexto("a\ndepois\nc\nd\ne\nnovo\ng\n"));
                painel.Mostrar(new ArquivoAlterado("a.txt", TipoAlteracao.Modificado), modelo);
                const string seletor = ".modified-in-monaco-diff-editor ";
                async Task Conferir(string linha)
                {
                    var script = ExpressaoDoAlvo(seletor, "mudanca", linha);
                    var limite = DateTime.UtcNow.AddSeconds(8);
                    while (await painel.AvaliarAsync(script) != "true")
                    {
                        if (DateTime.UtcNow > limite) throw new TimeoutException($"O diff não marcou a linha {linha}.");
                        await Task.Delay(50);
                    }
                }

                await Conferir("2");
                painel.Navegar(1);
                await Conferir("6");
                painel.Navegar(-1);
                await Conferir("2");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Conflito_move_o_marcador_do_resultado_entre_trechos()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                var arquivo = ConflitoDeDoisTrechos();
                string Alvo(int numero)
                {
                    var marca = JuncaoConflito.TextoDaMarca(numero, 2);
                    var linha = arquivo.Juncao.Resultado.Index()
                        .Single(par => par.Item == marca).Index + 1;
                    return ExpressaoDoAlvo("#resultado ", "conflito", linha.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                painel.Mostrar(arquivo);
                await EsperarNoEditorAsync(painel, Alvo(1));
                painel.Ir(1);
                await EsperarNoEditorAsync(painel, Alvo(2));
                painel.Ir(-1);
                await EsperarNoEditorAsync(painel, Alvo(1));
            }
            finally { janela.Close(); }
        });
    }

    static string ExpressaoDoAlvo(string painel, string classe, string linha) => $$"""
        (() => {
            const numeros = document.querySelectorAll('{{painel}}.gs-alvo-numero.gs-alvo-{{classe}}');
            const faixa = document.querySelector('{{painel}}.gs-alvo-linha.gs-alvo-{{classe}}');
            return numeros.length === 1 && numeros[0].textContent.trim() === '{{linha}}'
                && !!faixa && getComputedStyle(faixa).boxShadow !== 'none';
        })()
        """;

    [Fact]
    public void Conflito_distingue_as_alteracoes_e_pode_filtrar_os_trechos_pendentes()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoComAlteracoesComuns());
                const string seletorMargem = "#diff .gs-conflito-margem";
                const string faixaVermelha = "document.querySelectorAll('" + seletorMargem + "').length === 2";
                await EsperarNoEditorAsync(painel, faixaVermelha + " && !!document.querySelector('.gs-diff-palavra')");
                double LinhaDoBotao(System.Windows.FrameworkElement botao) => botao.TranslatePoint(new System.Windows.Point(), painel).Y;
                var linhaDasEscolhas = LinhaDoBotao(painel.BotaoAtual);
                linhaDasEscolhas.Should().BeGreaterThan(LinhaDoBotao(painel.BotaoProximaMudanca));
                LinhaDoBotao(painel.BotaoEntrando).Should().Be(linhaDasEscolhas);
                LinhaDoBotao(painel.BotaoDois).Should().Be(linhaDasEscolhas);
                await EsperarNoEditorAsync(painel, "!!document.querySelector('#resultado .gs-alvo-conflito')");
                painel.BotaoProximaMudanca.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                const string original = "#diff .original-in-monaco-diff-editor ";
                await EsperarNoEditorAsync(painel, ExpressaoDoAlvo(original, "mudanca", "2"));
                painel.BotaoProximaMudanca.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await EsperarNoEditorAsync(painel, ExpressaoDoAlvo(original, "mudanca", "4"));
                painel.BotaoMudancaAnterior.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await EsperarNoEditorAsync(painel, ExpressaoDoAlvo(original, "mudanca", "2"));
                (await painel.AvaliarAsync("!!document.querySelector('#resultado .gs-alvo-conflito')")).Should().Be("true");
                var cores = await painel.AvaliarAsync("""
                    ['.gs-diff-alterado', '.gs-diff-removido', '.gs-diff-adicionado', '.gs-conflito-lado']
                        .map(s => getComputedStyle(document.querySelector('#diff ' + s)).backgroundColor)
                    """);
                JsonSerializer.Deserialize<string[]>(cores).Should().HaveCount(4).And.OnlyHaveUniqueItems();
                (await painel.AvaliarAsync("getComputedStyle(document.querySelector('" + seletorMargem + "')).borderLeftWidth"))
                    .Should().Be("\"3px\"");

                const string exibicao = "document.querySelector('#diff').textContent.includes('remocao-isolada')";
                const string contexto = "document.querySelector('#diff').textContent.includes('contexto-4')";
                const string textoDoConflito = "document.querySelector('#diff').textContent.includes('conflito-atual')";
                painel.ChaveSoConflitos.IsChecked = true;
                painel.BotaoProximaMudanca.IsEnabled.Should().BeFalse();
                await EsperarNoEditorAsync(painel, "!(" + exibicao + ") && " + contexto + " && " + textoDoConflito + " && " + faixaVermelha);
                (await painel.LinhasDoResultadoAsync()).Should().Contain("adicao-isolada", "o filtro só muda o que é exibido");

                painel.ChaveSoConflitos.IsChecked = false;
                painel.BotaoProximaMudanca.IsEnabled.Should().BeTrue();
                await EsperarNoEditorAsync(painel, exibicao);
                painel.Escolher("entrando");
                await EsperarAsync(() => painel.Pendentes == 0);
                await EsperarNoEditorAsync(painel, "!document.querySelector('.gs-conflito-margem') && !!document.querySelector('.gs-diff-alterado')");
                painel.Desfazer();
                await EsperarNoEditorAsync(painel, faixaVermelha);
            }
            finally { janela.Close(); }
        });
    }

    static async Task EsperarNoEditorAsync(PainelConflitoMonaco painel, string expressao)
    {
        var limite = DateTime.UtcNow.AddSeconds(8);
        while (await painel.AvaliarAsync(expressao) != "true")
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException($"O Monaco não chegou ao estado esperado: {expressao}");
            await Task.Delay(50);
        }
    }

    static ArquivoEmConflito ConflitoComAlteracoesComuns()
    {
        string[] contexto = ["contexto-1", "contexto-2", "contexto-3", "contexto-4", "contexto-5"];
        string[] atual = ["inicio", "remocao-isolada", "ancora-1", "const cor = azul", "ancora-2", ..contexto, "conflito-atual", "fim"];
        string[] entrando = ["inicio", "ancora-1", "const cor = rosa", "ancora-2", "adicao-isolada", ..contexto, "conflito-entrando", "fim"];
        string[] origem = ["inicio", "remocao-isolada", "ancora-1", "const cor = azul", "ancora-2", ..contexto, "conflito-base", "fim"];
        string[] saida = [..entrando[..^2], Marca + " atual", "conflito-atual", Meio + " base", "conflito-base",
            Separa, "conflito-entrando", Fecha + " entrando", "fim"];
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n', atual) + "\n");
        return new ArquivoEmConflito("config.txt", atual, entrando, origem, JuncaoConflito.Ler(saida), FormatoArquivo.De(bytes), new LadosConflito());
    }
}
