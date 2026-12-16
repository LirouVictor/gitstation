using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Galeria;
using GitStation.Core.Armazenamento;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>Worktrees como sub-linhas: logo abaixo do principal, fora da contagem, recolhíveis e achadas pela busca.</summary>
public sealed class GradeComWorktreesTests : IDisposable
{
    readonly CoordenadorDeOperacoes _coordenador = new(new ExecutorDeOperacoes(), new SaidaDeOperacoes());

    public void Dispose() => _coordenador.Dispose();

    [Fact]
    public void Worktree_fica_sob_o_principal_recolhe_com_ele_e_aparece_na_busca_mesmo_recolhida()
    {
        var loja = new Projeto("loja", @"C:\exemplo\loja");
        var api = new Projeto("api", @"C:\exemplo\api");
        var hotfix = new Projeto("hotfix-frete", @"C:\exemplo\loja.worktrees\hotfix-frete") { WorktreeDe = loja.Caminho };
        var projetos = new ProjetosEmMemoria([loja, api], [hotfix]);
        using var grade = new GradeDeProjetosViewModel(projetos, new ConfiguracaoDeExemplo(), new LeitorDeExemplo(), _coordenador);

        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "hotfix-frete", "api");
        grade.Total.Should().Be(2, "worktree não conta como projeto");
        var principal = grade.Visiveis[0];
        principal.TemWorktrees.Should().BeTrue();
        principal.TextoDasWorktrees.Should().Be("1 worktree");
        grade.Visiveis[1].EhWorktree.Should().BeTrue();
        grade.Visiveis[1].EhWorktreeSolta.Should().BeFalse();

        grade.Visiveis[1].Marcado = true;
        projetos.Marcados.Should().ContainSingle().Which.Caminho.Should().Be(hotfix.Caminho);

        principal.WorktreesExpandidas = false;
        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "api");
        grade.Busca = "hotfix";
        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "hotfix-frete");
        grade.Busca = "";
        grade.MostrarPasta(hotfix.Caminho).Should().NotBeNull();
        principal.WorktreesExpandidas.Should().BeTrue("ir para a worktree expande o principal");
        grade.Visiveis.Should().HaveCount(3);
    }

    [Fact]
    public void Clicar_na_etiqueta_da_janela_principal_recolhe_e_expande_as_worktrees()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("worktree", "add", "-b", "hotfix/frete", Path.Combine(repo.Raiz, "wt", "hotfix-frete"));
        var dados = Directory.CreateTempSubdirectory("gitstation-recolher-worktrees-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", repo.Raiz]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    var grade = ((JanelaPrincipalViewModel)janela.DataContext).Grade;
                    await EsperarAsync(janela, () => grade.Visiveis.Any(i => i.EhWorktree));
                    var principal = grade.Visiveis.Single(i => i.TemWorktrees);

                    var etiqueta = Etiqueta(janela);
                    await ClicarAsync(janela, etiqueta);
                    principal.WorktreesExpandidas.Should().BeFalse();
                    principal.Marcado.Should().BeFalse("o clique na etiqueta não marca a linha");
                    grade.Visiveis.Should().NotContain(i => i.EhWorktree);
                    servicos.GetRequiredService<PreferenciasDaJanelaServico>().Valor.WorktreesRecolhidas.Should().Equal(principal.Caminho);

                    await ClicarAsync(janela, Etiqueta(janela));
                    principal.WorktreesExpandidas.Should().BeTrue();
                    grade.Visiveis.Should().Contain(i => i.EhWorktree);
                    servicos.GetRequiredService<PreferenciasDaJanelaServico>().Valor.WorktreesRecolhidas.Should().BeNull();

                    // Esquecidos com muitos stashes (como os de colegas): 5 na lista e "+N mais"; recolhido, só o resumo.
                    var lateral = ((JanelaPrincipalViewModel)janela.DataContext).BarraLateral;
                    var agora = DateTimeOffset.Now;
                    lateral.AtualizarBranchesParaLimpar([(new Projeto("loja-web", @"C:\loja-web"), new GitStation.Core.Estado.BranchesSobrando(9, 3))]);
                    lateral.AtualizarStashes([.. Enumerable.Range(1, 9).Select(i => (new Projeto($"projeto-{i}", $@"C:\p{i}"),
                        new GitStation.Core.Estado.StashesDoProjeto(i % 3 + 1, agora.AddDays(-i * 4))))], agora);
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Capturar(janela, "esquecidos-expandido");
                    await ClicarAsync(janela, (UIElement)janela.FindName("CabecalhoEsquecidos"));
                    lateral.EsquecidosRecolhidos.Should().BeTrue();
                    Capturar(janela, "esquecidos-recolhido");
                }
                finally { janela.Close(); }
            });
        }
        finally { dados.Delete(recursive: true); }

        static ToggleButton Etiqueta(Window janela) => Controles.Visuais.Descendentes(janela).OfType<ToggleButton>()
            .Single(b => b.IsVisible && b.Style == janela.FindResource("AlternadorDeWorktrees"));
    }

    // O clique passa pelos mesmos eventos de um clique real: PreviewMouseDown/MouseDown (túnel e bolha), que cada elemento traduz
    // em PreviewMouseLeftButtonDown/MouseLeftButtonDown, e o mesmo na volta do botão.
    static async Task ClicarAsync(Window janela, UIElement alvo)
    {
        foreach (var (tunel, bolha) in new[] { (Mouse.PreviewMouseDownEvent, Mouse.MouseDownEvent), (Mouse.PreviewMouseUpEvent, Mouse.MouseUpEvent) })
        {
            var preview = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = tunel, Source = alvo };
            alvo.RaiseEvent(preview);
            if (!preview.Handled) alvo.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = bolha, Source = alvo });
        }
        await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    static void Capturar(Window janela, string nome)
    {
        if (Environment.GetEnvironmentVariable("GS_CAPTURAS_WORKTREES") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        janela.UpdateLayout();
        var elemento = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(janela, 0);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(elemento);
        var imagem = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(elemento.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(elemento.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        imagem.Render(elemento);
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(imagem));
        using var arquivo = File.Create(Path.Combine(pasta, nome + ".png"));
        png.Save(arquivo);
    }

    static async Task EsperarAsync(Window janela, Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++) await Task.Delay(25);
        await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        condicao().Should().BeTrue();
    }
}
