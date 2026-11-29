using System.IO;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>Busca de arquivo do Explorador do repositório: sugestões por nome e caminho, Ctrl+P/Ctrl+F e Enter abre o arquivo.</summary>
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
        repo.Commitar("src/app/Pedido.java", "class Pedido {}\n", "Pedido");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<JanelaExploradorGit>();
                janela.Receber(new PedidoExploradorGit(repo.ComoProjeto()));
                (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
                janela.Show();
                try
                {
                    janela.InputBindings.OfType<KeyBinding>().Select(k => (k.Key, k.Modifiers))
                        .Should().Contain([(Key.P, ModifierKeys.Control), (Key.F, ModifierKeys.Control)]);
                    for (var i = 0; i < 100 && janela.BuscaDeArquivo.ItemsSource is null; i++) await Task.Delay(50);
                    janela.BuscaDeArquivo.ItemsSource.Should().NotBeNull("a lista de arquivos da revisão carrega sozinha");

                    await janela.AbrirArquivoAsync("pedido");

                    janela.Entradas.SelectedItem.Should().BeOfType<EntradaDaArvore>().Which.Caminho.Should().Be("src/app/Pedido.java");
                    for (var i = 0; i < 100 && janela.Conteudo.Text != "class Pedido {}\n"; i++) await Task.Delay(50);
                    janela.Conteudo.Text.Should().Be("class Pedido {}\n");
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
