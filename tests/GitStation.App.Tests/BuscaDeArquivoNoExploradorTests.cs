using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Wpf;

namespace GitStation.App.Tests;

/// <summary>Busca no Explorador do repositório pelo caminho e pelo conteúdo da prévia.</summary>
public sealed class BuscaDeArquivoNoExploradorTests
{
    static readonly EntradaDaArvore[] Arquivos =
    [
        new("README.md", "README.md", "1", "blob"),
        new("Pedido.java", "src/app/Pedido.java", "2", "blob"),
        new("PedidoTest.java", "test/app/PedidoTest.java", "3", "blob"),
    ];

    [Theory]
    [InlineData("src/app/Pedido.java", "src/app/Pedido.java")]
    [InlineData("SRC/APP/PEDIDO.JAVA", "src/app/Pedido.java")]
    [InlineData("app/pedido", "src/app/Pedido.java")]
    [InlineData("test pedido", "test/app/PedidoTest.java")]
    [InlineData("nada-disso", null)]
    public void Enter_abre_o_caminho_escolhido_ou_o_que_mais_combina(string texto, string? esperado) =>
        JanelaExploradorGit.Encontrar(Arquivos, texto)?.Caminho.Should().Be(esperado);

    [Fact]
    public void Enter_numa_sugestao_abre_a_pasta_do_arquivo_e_mostra_o_arquivo()
    {
        using var repo = RepositorioDescartavel.Criar();
        const string codigo = "class Pedido {\n    int quantidade;\n}\n";
        repo.Commitar("src/app/Pedido.java", codigo, "Pedido");
        repo.Commitar("src/app/Resumo.java", "class Resumo {}\n", "Resumo");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<JanelaExploradorGit>();
                janela.Receber(new PedidoExploradorGit(repo.ComoProjeto()));
                (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
                janela.Show();
                try
                {
                    janela.InputBindings.OfType<KeyBinding>().Select(k => (k.Key, k.Modifiers))
                        .Should().Contain((Key.P, ModifierKeys.Control));
                    for (var i = 0; i < 100 && janela.BuscaDeArquivo.ItemsSource is null; i++) await Task.Delay(50);
                    janela.BuscaDeArquivo.ItemsSource.Should().NotBeNull("a lista de arquivos da revisão carrega sozinha");
                    janela.BuscarNoConteudo().Should().BeNull("ainda não existe uma prévia de texto");
                    Visuais.Descendentes(janela.ArquivoMonaco).OfType<WebView2>().Should().BeEmpty();

                    await janela.AbrirArquivoAsync("pedido");

                    janela.Entradas.SelectedItem.Should().BeOfType<EntradaDaArvore>().Which.Caminho.Should().Be("src/app/Pedido.java");
                    if (AmbienteMonaco.ArquivosPresentes && AmbienteMonaco.VersaoDoRuntime() is not null)
                        await ConfirmarMonacoAsync(janela, codigo);
                    else
                        await ConfirmarPreviaClassicaAsync(janela, codigo);
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    static async Task ConfirmarMonacoAsync(JanelaExploradorGit janela, string codigo)
    {
        var painel = janela.ArquivoMonaco;
        await EsperarMonacoAsync(painel, "document.querySelector('#arquivo .view-lines')?.textContent.includes('Pedido') === true");
        await EsperarMonacoAsync(painel, "document.querySelectorAll('.monaco-editor').length === 1 && document.querySelector('#diff .monaco-diff-editor') === null");
        var web = Visuais.Descendentes(painel).OfType<WebView2>().Single();
        painel.IsVisible.Should().BeTrue();
        Visuais.Descendentes(painel).OfType<Pilula>().Should().BeEmpty();
        JanelaBase.PermiteAtalhoGlobal(janela.Entradas).Should().BeTrue();
        await MonacoNoNavegadorTests.ConferirSelecaoECopiaCompartilhadasAsync(web, painel.AvaliarAsync, "#arquivo", codigo);
        var atalho = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F && k.Modifiers == ModifierKeys.Control);
        atalho.Command.CanExecute(null).Should().BeTrue();
        atalho.Command.Execute(null);
        await EsperarMonacoAsync(painel, "!!document.querySelector('#arquivo .find-widget.visible .find-part :is(input, textarea)')");
        await painel.AvaliarAsync("""
            const campo = document.querySelector('#arquivo .find-widget.visible .find-part :is(input, textarea)');
            campo.value = 'Pedido';
            campo.dispatchEvent(new Event('input', { bubbles: true }));
            """);
        await EsperarMonacoAsync(painel, "!!document.querySelector('#arquivo .currentFindMatch, #arquivo .findMatch')");
        await MonacoNoNavegadorTests.ConferirFonteCompartilhadaAsync(janela, painel.AvaliarAsync, "#arquivo");

        var pediuBusca = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        painel.PediuBuscaDeArquivo += () => pediuBusca.TrySetResult();
        await painel.AvaliarAsync("window.dispatchEvent(new KeyboardEvent('keydown', { key: 'p', ctrlKey: true, cancelable: true }))");
        await pediuBusca.Task.WaitAsync(TimeSpan.FromSeconds(8));

        await janela.AbrirArquivoAsync("zzzzzz");
        janela.Status.Text.Should().StartWith("Nenhum arquivo");
        await janela.AbrirArquivoAsync("Resumo");
        janela.Status.Text.Should().StartWith("Visualizando");
        await EsperarMonacoAsync(painel, "document.querySelector('#arquivo .view-lines')?.textContent.includes('Resumo') === true");
        Visuais.Descendentes(painel).OfType<WebView2>().Should().ContainSingle().Which.Should().BeSameAs(web);
        await janela.RecarregarAsync();
        painel.IsVisible.Should().BeFalse();
        await EsperarMonacoAsync(painel, "!document.body.classList.contains('arquivo')");
    }

    static async Task EsperarMonacoAsync(PainelArquivoMonaco painel, string expressao)
    {
        var limite = DateTime.UtcNow.AddSeconds(20);
        while (await painel.AvaliarAsync(expressao) != "true")
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException($"A prévia do Monaco não chegou ao estado esperado: {expressao}");
            await Task.Delay(50);
        }
    }

    static async Task ConfirmarPreviaClassicaAsync(JanelaExploradorGit janela, string codigo)
    {
        for (var i = 0; i < 100 && janela.Conteudo.Text != codigo; i++) await Task.Delay(50);
        janela.Conteudo.Text.Should().Be(codigo);
        var busca = janela.BuscarNoConteudo();
        busca.Should().NotBeNull();
        busca!.SearchPattern = "Pedido";
        busca.FindNext();
        janela.Conteudo.SelectedText.Should().Be("Pedido");
        await janela.RecarregarAsync();
        busca.IsClosed.Should().BeTrue();
    }

    [Theory]
    [InlineData(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift, 1)]
    [InlineData(Key.Subtract, ModifierKeys.Control, -1)]
    [InlineData(Key.D0, ModifierKeys.Control, 0)]
    [InlineData(Key.OemPlus, ModifierKeys.None, null)]
    [InlineData(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Alt, null)]
    public void Zoom_reconhece_os_atalhos_sem_interceptar_a_digitacao(Key tecla, ModifierKeys modificadores, int? passo) =>
        PonteMonaco.PassoDoZoom(tecla, modificadores).Should().Be(passo);

    [Fact]
    public void Revisao_invalida_limpa_a_busca_e_ignora_indice_atrasado_do_outro_repositorio()
    {
        using var primeiro = RepositorioDescartavel.Criar();
        using var segundo = RepositorioDescartavel.Criar();
        primeiro.Commitar("antigo.txt", "antigo\n", "arquivo do primeiro repositório");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var git = new GitComArvoreAtrasada(GitDeTeste.Criar());
                var janela = ActivatorUtilities.CreateInstance<JanelaExploradorGit>(servicos, new ExploradorGit(git));
                janela.Receber(new PedidoExploradorGit(primeiro.ComoProjeto(), Arquivo: "antigo.txt"));
                var leituraAnterior = janela.RecarregarAsync();
                try
                {
                    await git.ArvoreLida.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    janela.BuscaDeArquivo.Text = "antigo";
                    janela.Receber(new PedidoExploradorGit(segundo.ComoProjeto(), "revisao-inexistente"));
                    await janela.RecarregarAsync();
                    var status = janela.Status.Text;
                    status.Should().NotBeEmpty().And.NotBe("Carregando…");

                    git.LiberarArvore.TrySetResult();
                    await leituraAnterior;
                    await janela.AbrirArquivoAsync("antigo");

                    janela.BuscaDeArquivo.ItemsSource.Should().BeNull();
                    janela.BuscaDeArquivo.IsEnabled.Should().BeFalse();
                    janela.BuscaDeArquivo.Text.Should().BeEmpty();
                    janela.Entradas.ItemsSource.Should().BeNull();
                    janela.Status.Text.Should().Be(status);
                }
                finally
                {
                    git.LiberarArvore.TrySetResult();
                    await leituraAnterior;
                    janela.Close();
                }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    [Fact]
    public void Trocar_arquivo_cancela_a_leitura_anterior_antes_de_pedir_o_blob()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("antigo.txt", "prévia antiga\n", "Antigo");
        repo.Commitar("novo.txt", "prévia nova\n", "Novo");
        var objetoAntigo = repo.Rodar("rev-parse", "HEAD:antigo.txt");
        var pasta = Directory.CreateTempSubdirectory("gitstation-cancelar-previa-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                var git = new GitComTamanhoAtrasado(GitDeTeste.Criar(), objetoAntigo);
                var janela = ActivatorUtilities.CreateInstance<JanelaExploradorGit>(servicos, new ExploradorGit(git));
                janela.Receber(new PedidoExploradorGit(repo.ComoProjeto()));
                (janela.Left, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, false, WindowStartupLocation.Manual);
                janela.Show();
                try
                {
                    for (var i = 0; i < 100 && !janela.BuscaDeArquivo.IsEnabled; i++) await Task.Delay(50);
                    await janela.AbrirArquivoAsync("antigo.txt");
                    await git.TamanhoLido.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    var listagens = git.ListagensDaPasta;
                    await janela.AbrirArquivoAsync("novo.txt");
                    await git.Cancelou.Task.WaitAsync(TimeSpan.FromSeconds(10));

                    if (AmbienteMonaco.ArquivosPresentes && AmbienteMonaco.VersaoDoRuntime() is not null)
                        await EsperarMonacoAsync(janela.ArquivoMonaco, "document.querySelector('#arquivo .view-lines')?.textContent.includes('nova') === true");
                    else
                    {
                        for (var i = 0; i < 100 && janela.Conteudo.Text != "prévia nova\n"; i++) await Task.Delay(50);
                        janela.Conteudo.Text.Should().Be("prévia nova\n");
                    }
                    git.PediuBlobAntigo.Should().BeFalse();
                    git.ListagensDaPasta.Should().Be(listagens);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    sealed class GitComTamanhoAtrasado(IGit git, string objeto) : IGit
    {
        public TaskCompletionSource TamanhoLido { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool PediuBlobAntigo { get; private set; }
        public int ListagensDaPasta { get; private set; }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            git.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos.Contains("ls-tree") && !args.Argumentos.Contains("--full-tree")) ListagensDaPasta++;
            var desteArquivo = args.Argumentos.Contains("cat-file") && args.Argumentos[^1] == objeto;
            if (desteArquivo && args.Argumentos.Contains("blob")) PediuBlobAntigo = true;
            var resultado = await git.ExecutarAsync(args, cancelar);
            if (desteArquivo && args.Argumentos.Contains("-s"))
            {
                using var registro = cancelar.Register(() => Cancelou.TrySetResult());
                TamanhoLido.TrySetResult();
                await Cancelou.Task.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None);
            }
            return resultado;
        }
    }

    sealed class GitComArvoreAtrasada(IGit git) : IGit
    {
        public TaskCompletionSource ArvoreLida { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LiberarArvore { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            git.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            var resultado = await git.ExecutarAsync(args, cancelar);
            if (args.Argumentos.Contains("--full-tree"))
            {
                ArvoreLida.TrySetResult();
                await LiberarArvore.Task.WaitAsync(cancelar);
            }
            return resultado;
        }
    }
}
