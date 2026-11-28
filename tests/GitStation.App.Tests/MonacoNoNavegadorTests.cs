using System.IO;
using System.Text;
using System.Windows;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

/// <summary>
/// O Monaco de verdade, num WebView2 fora da tela: a ponte C# ↔ JS e a lógica do diff.js e do conflito.js.
/// Sem WebView2 Runtime na máquina, os testes não têm o que exercitar e passam sem fazer nada.
/// </summary>
public sealed class MonacoNoNavegadorTests
{
    static readonly string Marca = new('<', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Meio = new('|', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Separa = new('=', JuncaoConflito.TamanhoDoMarcador);
    static readonly string Fecha = new('>', JuncaoConflito.TamanhoDoMarcador);

    static bool SemNavegador() => !AmbienteMonaco.ArquivosPresentes || AmbienteMonaco.VersaoDoRuntime() is null;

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
            var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\nb\nc\nd\n"), ArquivoTexto.DeTexto("a\nB\nc\nd\nE\n"));
            painel.Mostrar(new ArquivoAlterado("pasta/a.txt", TipoAlteracao.Modificado), modelo);
            await EsperarAsync(() => painel.TextoFicha.Text is "2 mudanças" or "Mudança 1 de 2");
            painel.Sujo.Should().BeFalse();
            janela.Close();
        });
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
