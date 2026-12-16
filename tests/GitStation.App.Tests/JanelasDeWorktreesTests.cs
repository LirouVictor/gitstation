using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitStation.App.Modulos.Worktrees;
using GitStation.Core.Armazenamento;
using GitStation.Core.Estado;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes;
using GitStation.Core.Repos;
using GitStation.Core.Worktrees;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>
/// Diálogos Nova worktree e Remover worktree sobre um repositório descartável. Com <c>GS_CAPTURAS_WORKTREES</c> apontando para uma
/// pasta, grava também a imagem de cada janela (para a revisão visual).
/// </summary>
public sealed class JanelasDeWorktreesTests
{
    [Fact]
    public void Nova_worktree_valida_os_tres_modos_e_monta_o_comando()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("worktree", "add", Path.Combine(repo.Raiz, "aberta"), "develop");
        File.WriteAllText(Path.Combine(repo.Caminho, ".gitignore"), ".env\n");
        File.WriteAllText(Path.Combine(repo.Caminho, ".env"), "x");
        ComServicos(async servicos =>
        {
            var janela = servicos.GetRequiredService<JanelaNovaWorktree>();
            janela.Receber(new PedidoDaNovaWorktree(repo.ComoProjeto("loja"), Branch: "hotfix/frete"));
            await ComJanela(janela, async () =>
            {
                var criar = (Button)janela.FindName("Criar");
                var comando = (TextBlock)janela.FindName("Comando");
                await EsperarAsync(() => criar.IsEnabled);
                comando.Text.Should().StartWith("git worktree add -b hotfix/frete -- ").And.EndWith(" main");
                ((TextBox)janela.FindName("Pasta")).Text.Should().EndWith(Path.Combine("w.worktrees", "hotfix-frete"));
                ((ListBox)janela.FindName("Ignorados")).Items.Cast<ArquivoIgnorado>().Should().ContainSingle(a => a.Caminho == ".env" && a.Marcado);
                Capturar(janela, "nova-worktree");

                Clicar((ToggleButton)janela.FindName("ModoExistente"));
                var branches = (ListBox)janela.FindName("Branches");
                await EsperarAsync(() => !criar.IsEnabled && branches.Items.Count > 0);
                var develop = branches.Items.Cast<OpcaoDeBranch>().Single(b => b.Nome == "develop");
                develop.Livre.Should().BeFalse("a develop já está aberta em outra pasta");
                develop.Nota.Should().Contain("aberta");
                branches.SelectedItem = branches.Items.Cast<OpcaoDeBranch>().Single(b => b.Nome == "feature/exemplo");
                await EsperarAsync(() => criar.IsEnabled);
                Capturar(janela, "nova-worktree-existente");

                Clicar((ToggleButton)janela.FindName("ModoRevisao"));
                await EsperarAsync(() => !criar.IsEnabled);
                ((TextBlock)janela.FindName("Validacao")).Text.Should().NotBeEmpty();
            });
        });
    }

    [Fact]
    public void Remover_worktree_mostra_o_que_tem_na_pasta_e_devolve_a_escolha()
    {
        using var repo = RepositorioDescartavel.Criar();
        var pasta = Path.Combine(repo.Raiz, "wt", "hotfix-frete");
        repo.Rodar("worktree", "add", "-b", "hotfix/frete", pasta);
        repo.Rodar("-C", pasta, "commit", "--allow-empty", "-m", "só aqui");
        File.WriteAllText(Path.Combine(pasta, "README.md"), "mudou\n");
        File.WriteAllText(Path.Combine(pasta, "novo.txt"), "x");
        ComServicos(async servicos =>
        {
            var git = GitDeTeste.Criar();
            var avancado = new GitAvancado(git, new ConsultasGit(git), new ExploradorGit(git));
            var previa = (await new RemocaoDeWorktree(git, avancado, new LeitorDeWorktrees(git, avancado, new LeitorDeEstado(git)))
                .PreverAsync(repo.Caminho, pasta)).Valor;
            var janela = servicos.GetRequiredService<JanelaRemoverWorktree>();
            janela.Receber(new PedidoDeRemocao(previa));
            await ComJanela(janela, async () =>
            {
                await Task.Yield();
                var situacao = (ItemsControl)janela.FindName("Situacao");
                situacao.Items.Count.Should().BeGreaterThanOrEqualTo(2, "alterados, não versionados e o commit só desta branch");
                var confirmar = (Button)janela.FindName("Confirmar");
                confirmar.Content.Should().Be("Guardar e remover");
                ((CheckBox)janela.FindName("ExcluirBranch")).IsChecked = true;
                Capturar(janela, "remover-worktree");
                ((RadioButton)janela.FindName("Descartar")).IsChecked = true;
                confirmar.Content.Should().Be("Descartar e remover");
                confirmar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                janela.Resultado.Should().Be(new OpcoesDeRemocao(DestinoDasAlteracoes.Descartar, ExcluirBranch: true));
            });
        });
    }

    [Fact]
    public void Janela_de_worktrees_mostra_lista_e_detalhe()
    {
        using var repo = RepositorioDescartavel.Criar();
        var pasta = Path.Combine(repo.Raiz, "wt", "hotfix-frete");
        repo.Rodar("worktree", "add", "-b", "hotfix/frete", pasta);
        File.WriteAllText(Path.Combine(pasta, "README.md"), "mudou\nmais\n");
        var sumida = Path.Combine(repo.Raiz, "wt", "antiga");
        repo.Rodar("worktree", "add", "-b", "feature/antiga", sumida);
        Directory.Delete(sumida, recursive: true);
        ComServicos(async servicos =>
        {
            var janela = servicos.GetRequiredService<JanelaDeWorktrees>();
            janela.Receber(repo.ComoProjeto("loja"));
            await ComJanela(janela, async () =>
            {
                var lista = (ListBox)janela.FindName("Pastas");
                await EsperarAsync(() => lista.Items.Count == 3);
                var linhas = lista.Items.Cast<LinhaDeWorktree>().ToList();
                linhas.Single(l => l.Branch == "feature/antiga").PastaExiste.Should().BeFalse();
                lista.SelectedItem = linhas.Single(l => l.Branch == "hotfix/frete");
                await EsperarAsync(() => ((ItemsControl)janela.FindName("Arquivos")).Items.Count == 1);
                Capturar(janela, "janela-worktrees");
            });
        });
    }

    static void Clicar(ToggleButton botao)
    {
        botao.IsChecked = true;
        botao.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    static void Capturar(Window janela, string nome)
    {
        if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WORKTREES") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        janela.UpdateLayout();
        var elemento = (FrameworkElement)VisualTreeHelper.GetChild(janela, 0);
        var dpi = VisualTreeHelper.GetDpi(elemento);
        var imagem = new RenderTargetBitmap((int)Math.Ceiling(elemento.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(elemento.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        imagem.Render(elemento);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var arquivo = File.Create(Path.Combine(pasta, nome + ".png"));
        png.Save(arquivo);
    }

    static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++) await Task.Delay(25);
        condicao().Should().BeTrue();
    }

    static void ComServicos(Func<IServiceProvider, Task> verificar)
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-worktrees-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                await verificar(servicos);
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    static async Task ComJanela(Window janela, Func<Task> verificar)
    {
        janela.ShowActivated = janela.ShowInTaskbar = false;
        janela.WindowStartupLocation = WindowStartupLocation.Manual;
        janela.Left = -3000;
        janela.Show();
        try
        {
            await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await verificar();
        }
        finally { if (janela.IsVisible) janela.Close(); }
    }
}
