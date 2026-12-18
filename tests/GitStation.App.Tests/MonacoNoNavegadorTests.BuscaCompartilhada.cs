using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Busca_compartilhada_abre_na_previa_do_historico(bool porLinhas)
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        const string depois = "início\nvalor novo\nfim\n";
        repo.Commitar("pedido.txt", "início\nvalor antigo\nfim\n", "Antes");
        repo.Commitar("pedido.txt", depois, "Depois");
        var revisao = repo.Rodar("rev-parse", "HEAD");
        Rodar(async () =>
        {
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados")));
            var janela = servicos.GetRequiredService<JanelaHistoricoDoArquivo>();
            janela.Receber(new PedidoDeArquivoGit(repo.ComoProjeto(), revisao, "pedido.txt", Trecho: porLinhas ? new(2, 2) : null));
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.TextoFicha.Text == "Mudança 1 de 1");
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, "#diff .modified-in-monaco-diff-editor", depois);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Busca_compartilhada_abre_no_diff_integrado()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        const string texto = "# Arquivo modificado\n\nvalor novo\n";
        var caminho = Path.Combine(repo.Caminho, "README.md");
        var antes = File.ReadAllText(caminho);
        File.WriteAllText(caminho, texto);
        Rodar(async () =>
        {
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).Criar(repo.Caminho);
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo?.Caminho == "README.md");
                var web = Visuais.Descendentes(janela).OfType<WebView2>().Single();
                await ConferirSelecaoECopiaCompartilhadasAsync(web, janela.Monaco.AvaliarAsync, "#diff .original-in-monaco-diff-editor", antes);
                const string editor = "#diff .modified-in-monaco-diff-editor";
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, editor, texto);
                await janela.Monaco.AvaliarAsync($$"""
                    (() => {
                        const campo = document.querySelector('{{editor}} .find-widget.visible .find-part :is(input, textarea)');
                        campo.value = 'valor novo';
                        campo.dispatchEvent(new InputEvent('input', { bubbles: true }));
                    })()
                    """);
                await EsperarElementoAsync(janela.Monaco.AvaliarAsync, $"{editor} .view-overlays :is(.findMatch, .currentFindMatch)");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public async Task Busca_compartilhada_abre_no_resultado_do_conflito()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        const string atual = "valor atual\n";
        const string entrando = "valor que vem\n";
        repo.Rodar("checkout", "develop");
        repo.Commitar("README.md", entrando, "Altera no develop");
        repo.Rodar("checkout", "main");
        repo.Commitar("README.md", atual, "Altera no main");
        var git = GitDeTeste.Criar();
        var merge = await git.ExecutarBrutoAsync(Git.Em(repo.Caminho).Comando("merge").Argumento("develop"));
        merge.Sucesso.Should().BeFalse();
        Rodar(async () =>
        {
            var janela = new JanelaConflito.Fabrica(new ServicoConflito(git)).Criar(repo.Caminho);
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo is not null);
                var resultado = string.Join('\n', await janela.Monaco.LinhasDoResultadoAsync());
                resultado.Should().Contain(JuncaoConflito.TextoDaMarca(1, 1));
                var web = Visuais.Descendentes(janela).OfType<WebView2>().Single();
                await ConferirSelecaoECopiaCompartilhadasAsync(web, janela.Monaco.AvaliarAsync, "#diff .original-in-monaco-diff-editor", atual.TrimEnd('\n'));
                await ConferirSelecaoECopiaCompartilhadasAsync(web, janela.Monaco.AvaliarAsync, "#diff .modified-in-monaco-diff-editor", entrando.TrimEnd('\n'));
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, "#resultado", resultado);
            }
            finally { janela.Close(); }
        });
    }

    static void AbrirJanelaDeBusca(Window janela)
    {
        (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
        janela.Show();
    }

    static async Task ConferirBuscaCompartilhadaAsync(Window janela, Func<string, Task<string>> avaliar, string editor, string texto)
    {
        await EsperarAsync(() => janela.InputBindings.OfType<KeyBinding>().Any(k => k.Key == Key.F && k.Command.CanExecute(null)));
        var atalho = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F && k.Modifiers == ModifierKeys.Control);
        var web = Visuais.Descendentes(janela).OfType<WebView2>().Single();
        await ConferirSelecaoECopiaCompartilhadasAsync(web, avaliar, editor, texto);
        atalho.Command.Execute(null);
        var campo = $"{editor} .find-widget.visible .find-part :is(input, textarea)";
        await EsperarElementoAsync(avaliar, campo);
        await avaliar($"document.querySelector('{editor} .find-widget .codicon-widget-close').click()");
        (await avaliar("window.dispatchEvent(new KeyboardEvent('keydown', { key: 'f', ctrlKey: true, cancelable: true }))")).Should().Be("false");
        await EsperarElementoAsync(avaliar, campo);
        await ConferirFonteCompartilhadaAsync(janela, avaliar, editor);
    }

    internal static async Task ConferirSelecaoECopiaCompartilhadasAsync(WebView2 web, Func<string, Task<string>> avaliar, string editor, string texto)
    {
        JanelaBase.PermiteAtalhoGlobal(web).Should().BeFalse();
        await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Emulation.setFocusEmulationEnabled", "{\"enabled\":true}");
        var seletor = $"{editor} :is(.native-edit-context, textarea.inputarea)";
        await EsperarElementoAsync(avaliar, seletor);
        var ponto = JsonSerializer.Deserialize<double[]>(await avaliar($$"""
            (() => {
                const linha = document.querySelector('{{editor}} .view-line');
                const r = linha.getBoundingClientRect();
                return [r.left + 4, r.top + r.height / 2];
            })()
            """))!;
        foreach (var tipo in new[] { "mousePressed", "mouseReleased" })
        {
            var clique = JsonSerializer.Serialize(new { type = tipo, button = "left", clickCount = 1, x = ponto[0], y = ponto[1] });
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", clique);
        }
        (await avaliar($"document.activeElement.matches('{seletor}')")).Should().Be("true");
        const int ctrl = 2;
        foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
        {
            var tecla = JsonSerializer.Serialize(new { type = tipo, modifiers = ctrl, key = "a", code = "KeyA", windowsVirtualKeyCode = 65 });
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", tecla);
        }

        var selecionou = $$"""
            (() => {
                const editor = document.querySelector('{{editor}}');
                const linha = [...editor.querySelectorAll('.view-line')].find(l => l.textContent.trim());
                const range = document.createRange();
                range.selectNodeContents(linha);
                const texto = range.getBoundingClientRect();
                const faixas = [...editor.querySelectorAll('.selected-text')].map(selecao => {
                    const faixa = selecao.getBoundingClientRect();
                    return { top: faixa.top, bottom: faixa.bottom, left: faixa.left, right: faixa.right };
                });
                const linhaSelecionada = faixas.some(faixa => faixa.top <= texto.top + 1 && faixa.bottom >= texto.bottom - 1
                    && faixa.left <= texto.left + 1 && faixa.right >= texto.right - 1);
                return { linhaSelecionada, texto: texto.toJSON(), faixas, foco: document.activeElement?.className };
            })()
            """;
        string resultado = "";
        for (var tentativa = 0; tentativa < 60; tentativa++)
        {
            resultado = await avaliar(selecionou);
            if (resultado.Contains("\"linhaSelecionada\":true", StringComparison.Ordinal))
            {
                await ConferirCopiaAsync(avaliar, seletor, texto);
                return;
            }
            await Task.Delay(50);
        }
        throw new InvalidOperationException($"Ctrl+A não marcou o texto em {editor}: {resultado}");
    }

    static async Task ConferirCopiaAsync(Func<string, Task<string>> avaliar, string seletor, string texto)
    {
        // Um evento de teclado sintético não executa a ação padrão de cópia. Reproduz essa ação com DataTransfer em memória.
        var json = await avaliar($$"""
            (() => {
                const entrada = document.activeElement;
                if (!entrada.matches('{{seletor}}')) return null;
                const dados = new DataTransfer();
                const copiar = () => {
                    entrada.dispatchEvent(new ClipboardEvent('copy', { bubbles: true, cancelable: true, clipboardData: dados }));
                    return true;
                };
                const executar = document.execCommand;
                document.execCommand = (comando, ...args) => comando.toLowerCase() === 'copy' ? copiar() : executar.call(document, comando, ...args);
                try {
                    const tecla = new KeyboardEvent('keydown', { key: 'c', code: 'KeyC', keyCode: 67, ctrlKey: true, bubbles: true, cancelable: true });
                    if (entrada.dispatchEvent(tecla)) copiar();
                    return dados.getData('text/plain');
                } finally {
                    document.execCommand = executar;
                }
            })()
            """);
        var copiado = JsonSerializer.Deserialize<string>(json);
        copiado.Should().NotBeNull("o editor de código ainda tem foco ao copiar");
        copiado!.ReplaceLineEndings("\n").Should().Be(texto.ReplaceLineEndings("\n"), "Ctrl+C copia o documento inteiro selecionado por Ctrl+A");
    }

    internal static async Task ConferirFonteCompartilhadaAsync(Window janela, Func<string, Task<string>> avaliar, string editor)
    {
        var fonte = $"parseFloat(getComputedStyle(document.querySelector('{editor} .view-lines')).fontSize)";
        await EsperarElementoAsync(avaliar, $"{editor} .view-lines");
        var inicial = JsonSerializer.Deserialize<int>(await avaliar(fonte));
        var aumentar = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.OemPlus && k.Modifiers == ModifierKeys.Control);
        aumentar.Command.CanExecute(null).Should().BeTrue();
        aumentar.Command.Execute(null);
        await EsperarFonteAsync(inicial + 1);

        var diminuir = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.OemMinus && k.Modifiers == ModifierKeys.Control);
        diminuir.Command.Execute(null);
        await EsperarFonteAsync(inicial);
        diminuir.Command.Execute(null);
        await EsperarFonteAsync(inicial - 1);

        var restaurar = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.D0 && k.Modifiers == ModifierKeys.Control);
        restaurar.Command.Execute(null);
        await EsperarFonteAsync(inicial);

        async Task EsperarFonteAsync(int tamanho)
        {
            using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (JsonSerializer.Deserialize<int>(await avaliar(fonte)) != tamanho) await Task.Delay(50, prazo.Token);
        }
    }

    static async Task EsperarElementoAsync(Func<string, Task<string>> avaliar, string seletor)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (await avaliar($"!!document.querySelector('{seletor}')") != "true") await Task.Delay(50, prazo.Token);
    }
}
