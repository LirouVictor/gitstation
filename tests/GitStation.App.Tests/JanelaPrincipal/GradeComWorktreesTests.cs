using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GitStation.App.Galeria;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Estado;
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

    [Fact]
    public void Worktree_criada_e_removida_fora_do_app_entra_e_sai_no_F5_com_uma_releitura_e_sem_linha_duplicada()
    {
        using var repo = RepositorioDescartavel.Criar();
        var dados = Directory.CreateTempSubdirectory("gitstation-releitura-worktrees-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                var principal = Path.GetFullPath(repo.Caminho);
                var config = new ReleituraContada(new ConfiguracaoDeProjetos(new PastaDeDados(dados.FullName),
                    () => new CatalogoDeProjetos { Repositorios = [principal] }));
                var leitor = new LeitorContado();
                using var grade = new GradeDeProjetosViewModel(new ProjetosConfigurados(config), config, leitor, _coordenador);
                var pasta = Path.Combine(repo.Raiz, "wt", "externa");

                // Fora do dispatcher: o Rodar do TestKit espera o processo de forma síncrona.
                await Task.Run(() => repo.Rodar("worktree", "add", "-b", "externa", pasta));
                await AtualizarAsync(grade);
                grade.Visiveis.Select(i => i.Caminho).Should().Equal(principal, Path.GetFullPath(pasta));
                config.Releituras.Should().Be(1, "a grade refeita pela worktree nova não relê o registro de novo");
                leitor.Leituras.Should().Be(1);

                await Task.Run(() => repo.Rodar("worktree", "remove", "--force", pasta));
                await AtualizarAsync(grade);
                grade.Visiveis.Select(i => i.Caminho).Should().Equal(principal);
                config.Releituras.Should().Be(2);
                leitor.Leituras.Should().Be(2);
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    [Fact]
    public void F5_e_foco_durante_a_descoberta_viram_uma_leitura_so_que_ja_inclui_a_worktree_nova()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var config = new DescobertaControlada([_loja]);
            var leitor = new LeitorContado();
            using var grade = new GradeDeProjetosViewModel(new ProjetosConfigurados(config), config, leitor, _coordenador);

            var f5 = grade.AtualizarAsync();
            grade.Lendo.Should().BeTrue("a descoberta já faz parte da leitura");
            await grade.AtualizarAsync();
            await grade.AtualizarAoFocarAsync();
            config.Releituras.Should().Be(1);
            leitor.Leituras.Should().Be(0, "a situação só é lida depois da descoberta");

            config.Concluir([_hotfix]);
            await f5;
            grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "hotfix-frete");
            leitor.Lidos.Should().ContainSingle().Which.Select(p => p.Nome).Should().Equal("loja", "hotfix-frete");
            grade.Lendo.Should().BeFalse();
        });
    }

    [Fact]
    public void Configuracao_salva_durante_a_descoberta_vale_para_a_mesma_leitura_sem_reler()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var config = new DescobertaControlada([_loja]);
            var leitor = new LeitorContado();
            using var grade = new GradeDeProjetosViewModel(new ProjetosConfigurados(config), config, leitor, _coordenador);

            var f5 = grade.AtualizarAsync();
            config.Trocar([_loja, _api]);
            grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "api");
            config.Concluir(null);
            await f5;
            leitor.Lidos.Should().ContainSingle().Which.Select(p => p.Nome).Should().Equal("loja", "api");
            config.Releituras.Should().Be(1);
            grade.Lendo.Should().BeFalse();
        });
    }

    [Fact]
    public void Fechar_durante_a_descoberta_cancela_e_nao_le_nem_refaz_a_grade()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var config = new DescobertaControlada([_loja]);
            var leitor = new LeitorContado();
            var grade = new GradeDeProjetosViewModel(new ProjetosConfigurados(config), config, leitor, _coordenador);

            var f5 = grade.AtualizarAsync();
            grade.Dispose();
            config.Cancelamentos.Should().ContainSingle().Which.IsCancellationRequested.Should().BeTrue();
            config.Concluir([_hotfix]);
            await f5;
            leitor.Leituras.Should().Be(0);
            grade.Visiveis.Select(i => i.Nome).Should().Equal("loja");
            config.Worktrees.Should().BeEmpty("a releitura cancelada não publica");
        });
    }

    static readonly Projeto _loja = new("loja", @"C:\exemplo\loja");
    static readonly Projeto _api = new("api", @"C:\exemplo\api");
    static readonly Projeto _hotfix = new("hotfix-frete", @"C:\exemplo\loja.worktrees\hotfix-frete") { WorktreeDe = _loja.Caminho };

    static async Task AtualizarAsync(GradeDeProjetosViewModel grade)
    {
        await grade.AtualizarAsync();
        for (var i = 0; i < 400 && grade.Lendo; i++) await Task.Delay(10);
        grade.Lendo.Should().BeFalse();
    }

    /// <summary>Configuração real, contando as releituras do registro de worktrees.</summary>
    sealed class ReleituraContada(ConfiguracaoDeProjetos real) : IConfiguracaoDeProjetos
    {
        public int Releituras { get; private set; }

        public void ReleWorktrees()
        {
            Releituras++;
            real.ReleWorktrees();
        }

        public Task ReleWorktreesAsync(CancellationToken cancelar = default)
        {
            Releituras++;
            return real.ReleWorktreesAsync(cancelar);
        }

        public CatalogoDeProjetos Catalogo => real.Catalogo;
        public IReadOnlyList<Projeto> Projetos => real.Projetos;
        public IReadOnlyList<Projeto> Worktrees => real.Worktrees;
        public string Aviso => real.Aviso;
        public bool Ligado => real.Ligado;
        public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => real.Salvar(catalogo);
        public Resultado<Nada> SalvarModoBeta(bool ligado) => real.SalvarModoBeta(ligado);
        public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) =>
            real.SalvarRaiz(raiz, encontrados, mostrados);

        public event EventHandler? Alterado
        {
            add => real.Alterado += value;
            remove => real.Alterado -= value;
        }
    }

    /// <summary>Descoberta que só termina quando o teste manda, seguindo o contrato de <see cref="IConfiguracaoDeProjetos.ReleWorktreesAsync"/>.</summary>
    sealed class DescobertaControlada(IReadOnlyList<Projeto> projetos) : IConfiguracaoDeProjetos
    {
        TaskCompletionSource<IReadOnlyList<Projeto>?>? _pendente;

        public int Releituras { get; private set; }
        public List<CancellationToken> Cancelamentos { get; } = [];
        public CatalogoDeProjetos Catalogo { get; } = new();
        public IReadOnlyList<Projeto> Projetos { get; private set; } = projetos;
        public IReadOnlyList<Projeto> Worktrees { get; private set; } = [];
        public string Aviso => "";
        public bool Ligado => false;
        public event EventHandler? Alterado;

        public async Task ReleWorktreesAsync(CancellationToken cancelar = default)
        {
            Releituras++;
            Cancelamentos.Add(cancelar);
            _pendente = new();
            var lidas = await _pendente.Task;
            cancelar.ThrowIfCancellationRequested();
            if (lidas is null) return;
            Worktrees = lidas;
            Alterado?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Termina a descoberta; nulo é "nada mudou".</summary>
        public void Concluir(IReadOnlyList<Projeto>? worktrees) => _pendente!.SetResult(worktrees);

        public void Trocar(IReadOnlyList<Projeto> novos)
        {
            Projetos = novos;
            Alterado?.Invoke(this, EventArgs.Empty);
        }

        public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => Resultado.Ok();
        public Resultado<Nada> SalvarModoBeta(bool ligado) => Resultado.Ok();
        public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) => Resultado.Ok();
    }

    sealed class LeitorContado : ILeitorDeSituacao
    {
        public int Leituras { get; private set; }

        public List<IReadOnlyList<Projeto>> Lidos { get; } = [];

        public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
        {
            Leituras++;
            Lidos.Add(projetos);
            return Task.FromResult<IReadOnlyList<SituacaoDoProjeto>>([.. projetos.Select(p => new SituacaoDoProjeto(new EstadoDoProjeto(p), ""))]);
        }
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
