using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>
/// Blame no Monaco (coluna de blocos por commit, clique abre o diff) e as linhas do histórico do arquivo. Os testes com o
/// navegador rodam o Monaco num WebView2 fora da tela e passam sem fazer nada onde não há WebView2 Runtime.
/// </summary>
public sealed class BlameEHistoricoDoArquivoTests
{
    static readonly DateTimeOffset Agora = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    static CommitDoBlame Commit(char letra, string autor, int diasAtras, string caminho = "src/Pedido.java") =>
        new(new string(letra, 40), autor, autor.ToLowerInvariant() + "@exemplo.com", Agora.AddDays(-diasAtras), $"Resumo {letra}", caminho);

    static BlameDoArquivo Blame()
    {
        var (a, b) = (Commit('a', "Ana", 400), Commit('b', "Bia", 3));
        return new BlameDoArquivo("src/Pedido.java", "HEAD", [],
            [new(1, 2, a), new(3, 3, b), new(4, 6, a)],
            new Dictionary<string, string> { [a.Hash] = "Resumo a\n\nCorpo inteiro da mensagem." });
    }

    const string Codigo = "class Pedido {\n  int total;\n  String cliente;\n  void total() {}\n  // fim\n}\n";

    [Fact]
    public void Mensagem_do_blame_manda_cada_commit_uma_vez_e_os_blocos_apontando_para_ele()
    {
        var json = JsonSerializer.SerializeToElement(PainelBlameMonaco.Mensagem(Blame(), Codigo, Agora));

        var commits = json.GetProperty("commits").EnumerateArray().ToArray();
        commits.Should().HaveCount(2);
        commits[0].GetProperty("curto").GetString().Should().Be("aaaaaaa");
        commits[0].GetProperty("relativa").GetString().Should().Be("há 1 ano");
        commits[0].GetProperty("mensagem").GetString().Should().Be("Resumo a\n\nCorpo inteiro da mensagem.");
        commits[0].GetProperty("idade").GetDouble().Should().Be(1, "o mais velho do arquivo");
        commits[1].GetProperty("relativa").GetString().Should().Be("há 3 dias");
        commits[1].GetProperty("mensagem").GetString().Should().Be("Resumo b", "sem mensagem inteira, vale o resumo");
        commits[1].GetProperty("idade").GetDouble().Should().Be(0);
        json.GetProperty("blocos").EnumerateArray().Select(b => (b.GetProperty("i").GetInt32(), b.GetProperty("f").GetInt32(), b.GetProperty("c").GetInt32()))
            .Should().Equal((1, 2, 0), (3, 3, 1), (4, 6, 0));
    }

    [Fact]
    public void Texto_do_blame_detecta_a_codificacao_e_recusa_binario()
    {
        PainelBlameMonaco.TextoDoArquivo(System.Text.Encoding.UTF8.GetBytes("ação\n")).Should().Be("ação\n");
        PainelBlameMonaco.TextoDoArquivo([0x50, 0x00, 0x4E]).Should().BeNull();
    }

    [Fact]
    public void Linhas_do_historico_mostram_renome_e_mais_menos()
    {
        var hash = new string('c', 40);
        CommitDoArquivo C(string assunto, string caminho, string? anterior, char status, int? mais, int? menos) =>
            new(hash, "Ana", "ana@exemplo.com", Agora.AddDays(-2), assunto, caminho, anterior, status, mais, menos);
        var linhas = LinhaDoHistoricoDoArquivo.Montar(
            [C("Renomeia", "novo.txt", "velho.txt", 'R', 1, 0), C("Edita", "velho.txt", null, 'M', 2, 1), C("Merge", "velho.txt", null, ' ', null, null)],
            "novo.txt", Agora);

        linhas[0].Renome.Should().Be("renomeado de velho.txt");
        linhas[0].Arquivo.Should().Be(new ArquivoAlterado("novo.txt", TipoAlteracao.Renomeado, "velho.txt"));
        (linhas[0].Mais, linhas[0].Menos).Should().Be(("+1", "−0"));
        linhas[1].Renome.Should().Be("velho.txt", "antes do renome o arquivo tinha o nome antigo");
        linhas[1].Quando.Should().Be("há 2 dias");
        linhas[2].Mais.Should().BeEmpty();
        linhas[2].DicaDasLinhas.Should().Contain("merge");
    }

    [Theory]
    [InlineData("  AB12  ", "ab12")]
    [InlineData("corrige", "ab12")]
    [InlineData("bia", "cd34")]
    [InlineData("ana@", "ab12")]
    [InlineData("pedido", "ab12,cd34")]
    [InlineData("  ", "ab12,cd34")]
    [InlineData("ausente", "")]
    public void Busca_do_historico_filtra_commits_sem_mudar_a_ordem(string busca, string hashes)
    {
        var linhas = LinhaDoHistoricoDoArquivo.Montar(
            [new("ab12", "Ana", "ana@exemplo.com", Agora, "Corrige pedido", "Pedido.java", null, 'M', 1, 1),
             new("cd34", "Bia", "bia@exemplo.com", Agora.AddDays(-1), "Cria pedido", "Pedido.java", null, 'A', 5, 0)],
            "Pedido.java", Agora);

        var filtradas = JanelaHistoricoDoArquivo.FiltrarCommits(linhas, busca);

        string.Join(",", filtradas.Select(l => l.Commit.Hash)).Should().Be(hashes);
    }

    [Fact]
    public void Blame_no_monaco_desenha_um_bloco_por_trecho_e_o_clique_pede_o_commit()
    {
        if (!AmbienteMonaco.ArquivosPresentes || AmbienteMonaco.VersaoDoRuntime() is null) return;
        AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var painel = new PainelBlameMonaco();
            var janela = new Window { Content = painel, Width = 1100, Height = 600, Left = -3000, Top = 0, ShowActivated = false, WindowStyle = WindowStyle.None };
            janela.Show();
            (await painel.IniciarAsync()).Should().BeTrue("o WebView2 Runtime existe nesta máquina");
            var blocos = -1;
            (string Hash, string Caminho, bool Todos)? pedido = null;
            painel.Carregou += n => blocos = n;
            painel.PediuCommit += (h, c, t) => pedido = (h, c, t);

            painel.Mostrar(Blame(), Codigo, agora: Agora);
            await EsperarAsync(() => blocos == 3);

            var naTela = await AvaliarAsync(painel,
                "JSON.stringify([...document.querySelectorAll('.gs-bloco')].map(d => d.children[1].textContent + ' ' + d.children[2].textContent + ' ' + d.children[3].textContent))");
            naTela.Should().Be("[\"aaaaaaa Ana há 1 ano\",\"bbbbbbb Bia há 3 dias\",\"aaaaaaa Ana há 1 ano\"]");
            (await AvaliarAsync(painel, "document.querySelector('#blame-editor .view-lines').textContent.includes('cliente;')")).Should().Be("true");
            // Mesma sintaxe do diff: a palavra-chave tem outra cor que o nome da classe.
            // A linguagem carrega e tokeniza depois de mostrar: espera as cores chegarem.
            const string Cores = "(() => { const s = [...document.querySelectorAll('#blame-editor .view-line span span')]; " +
                "const a = s.find(x => x.textContent.trim() === 'class'), b = s.find(x => x.textContent.trim() === 'Pedido'); " +
                "return !!a && !!b && getComputedStyle(a).color !== getComputedStyle(b).color; })()";
            var colorido = "false";
            for (var i = 0; i < 100 && colorido != "true"; i++, await Task.Delay(100)) colorido = await AvaliarAsync(painel, Cores);
            colorido.Should().Be("true");

            await AvaliarAsync(painel, "document.querySelectorAll('.gs-bloco')[1].dispatchEvent(new MouseEvent('click', { bubbles: true, ctrlKey: true }))");
            await EsperarAsync(() => pedido is not null);
            pedido.Should().Be((new string('b', 40), "src/Pedido.java", true));
            janela.Close();
        });
    }

    [Fact]
    public void Ctrl_f_abre_a_busca_no_blame_a_partir_da_janela_e_da_coluna_de_commits()
    {
        if (!AmbienteMonaco.ArquivosPresentes || AmbienteMonaco.VersaoDoRuntime() is null) return;
        AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-blame-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<JanelaBlame>();
                (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
                janela.Show();
                try { await ConferirBuscaAsync(janela); }
                finally { janela.Close(); }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    static async Task ConferirBuscaAsync(JanelaBlame janela)
    {
        var painel = janela.Painel;
        (await painel.IniciarAsync()).Should().BeTrue();
        painel.Mostrar(Blame(), Codigo, agora: Agora);
        await EsperarNoEditorAsync(painel, "!!document.querySelector('#blame .gs-bloco')");
        var web = Visuais.Descendentes(painel).OfType<Microsoft.Web.WebView2.Wpf.WebView2>().Single();
        await MonacoNoNavegadorTests.ConferirSelecaoECopiaCompartilhadasAsync(web, painel.AvaliarAsync, "#blame-editor", Codigo);
        var atalho = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F && k.Modifiers == ModifierKeys.Control);
        atalho.Command.Execute(null);

        const string aberta = "!!document.querySelector('#blame-editor .find-widget.visible')";
        await EsperarNoEditorAsync(painel, aberta);
        await painel.AvaliarAsync("""
            const campo = document.querySelector('#blame-editor .find-widget.visible .find-part :is(input, textarea)');
            campo.value = 'total';
            campo.dispatchEvent(new Event('input', { bubbles: true }));
            """);
        await EsperarNoEditorAsync(painel, "!!document.querySelector('#blame-editor .findMatch')");
        await painel.AvaliarAsync("document.querySelector('#blame-editor .find-widget .codicon-widget-close').click()");
        await EsperarNoEditorAsync(painel, "!" + aberta);

        (await painel.AvaliarAsync("""
            document.querySelector('#blame-coluna').dispatchEvent(new KeyboardEvent('keydown', {
                key: 'f', ctrlKey: true, bubbles: true, cancelable: true
            }))
            """)).Should().Be("false");
        await EsperarNoEditorAsync(painel, aberta);
        await MonacoNoNavegadorTests.ConferirFonteCompartilhadaAsync(janela, painel.AvaliarAsync, "#blame-editor");
    }

    static async Task EsperarNoEditorAsync(PainelBlameMonaco painel, string condicao)
    {
        var limite = DateTime.UtcNow.AddSeconds(20);
        while (await painel.AvaliarAsync(condicao) != "true")
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException($"O Blame não chegou ao estado esperado: {condicao}");
            await Task.Delay(50);
        }
    }

    static async Task<string> AvaliarAsync(PainelBlameMonaco painel, string script)
    {
        var json = await painel.AvaliarAsync(script);
        return json.StartsWith('"') ? JsonSerializer.Deserialize<string>(json)! : json;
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
}
