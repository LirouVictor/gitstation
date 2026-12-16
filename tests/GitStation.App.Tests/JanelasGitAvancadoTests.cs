using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.OperacoesLote.Formulario;
using GitStation.App.Modulos.Worktrees;
using GitStation.Core.Armazenamento;
using GitStation.Core.Historico;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace GitStation.App.Tests;

public sealed class JanelasGitAvancadoTests
{
    [Fact]
    public async Task Rolar_a_grade_do_historico_carrega_commits_mais_antigos()
    {
        using var repo = RepositorioDescartavel.Criar();
        await PainelDeHistoricoTests.CriarHistoricoLongoAsync(repo.Caminho, GitDeTeste.Criar());
        repo.Rodar("checkout", "volume");
        ComServicos(async servicos =>
        {
            var historico = servicos.GetRequiredService<JanelaCherryPick>();
            historico.Receber(repo.ComoProjeto());
            await ComJanela(historico, async () =>
            {
                var grade = Visuais.Descendentes(historico).OfType<GradePadrao>().Single(g => g.Name == "GradeCommits");
                await EsperarAsync(() => grade.Items.Count == 300);
                grade.ScrollIntoView(grade.Items[299]);
                await EsperarAsync(() => grade.Items.Count == 311);
                grade.Items.OfType<LinhaDeCommit>().Should().ContainSingle(linha => linha.Assunto == "fora-do-recorte");
            });
        });
    }

    [Fact]
    public void Fechar_historico_libera_os_commits_com_o_provedor_do_app_ainda_vivo()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        ComServicos(async servicos =>
        {
            var janelas = servicos.GetRequiredService<IServicoDeJanelas>();
            var fechado = await AbrirEFecharHistoricoAsync(janelas, repo.ComoProjeto());
            // O fechamento invalida as leituras pendentes, mas as continuações ainda precisam sair do Dispatcher.
            await EsperarAsync(() =>
            {
                GC.Collect();
                return !fechado.TryGetTarget(out _);
            });
            GC.KeepAlive(servicos);
        });
    }

    static async Task<WeakReference<CommitLinha>> AbrirEFecharHistoricoAsync(IServicoDeJanelas janelas, Projeto projeto)
    {
        janelas.Abrir(CherryPickModulo.JanelaDeConsulta, projeto);
        try
        {
            var janela = Application.Current.Windows.OfType<JanelaCherryPick>().Single(j => j.IsVisible);
            var painel = janela.Modelo.Paineis.Single();
            await EsperarAsync(() => painel.Visao is { IsEmpty: false });
            return new(painel.Visao!.Cast<LinhaDeCommit>().First().Commit);
        }
        finally { janelas.Fechar(CherryPickModulo.JanelaDeConsulta); }
    }

    [Fact]
    public void Historico_libera_combinacao_e_revisa_mensagem_e_arquivos_sem_reescrever_ao_cancelar()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        var head = repo.Rodar("rev-parse", "HEAD");
        ComServicos(async servicos =>
        {
            var historico = servicos.GetRequiredService<JanelaCherryPick>();
            historico.Receber(repo.ComoProjeto());
            await ComJanela(historico, async () =>
            {
                var grade = Visuais.Descendentes(historico).OfType<GradePadrao>().Single(g => g.Name == "GradeCommits");
                await EsperarAsync(() => grade.Items.Count >= 2);
                var combinar = Visuais.Descendentes(historico).OfType<Pilula>().Single(p => p.Texto == "Combinar commits…");
                grade.SelectedItem = grade.Items[0];
                combinar.IsEnabled.Should().BeFalse();
                grade.SelectedItems.Add(grade.Items[1]);
                combinar.IsEnabled.Should().BeTrue();
                async Task RevisarAsync()
                {
                    JanelaDeFormulario? revisao = null;
                    await EsperarAsync(() => (revisao = Application.Current.Windows.OfType<JanelaDeFormulario>()
                        .FirstOrDefault(j => j.IsVisible)) is not null);
                    try
                    {
                        var controles = Visuais.Descendentes(revisao!).ToList();
                        controles.OfType<TextBox>().Should().Contain(t => t.Text.Contains("Primeiro") && t.Text.Contains("Segundo"));
                        var arquivos = controles.OfType<ListBox>().Single(l => l.Items.Cast<string>().Any(s => s.StartsWith("a.txt", StringComparison.Ordinal)));
                        arquivos.Items.Cast<string>().Should().Contain(s => s.StartsWith("b.txt", StringComparison.Ordinal));
                        arquivos.SelectedIndex = 0;
                        controles.OfType<Button>().Single(b => Equals(b.Content, "Ver diff")).IsEnabled.Should().BeTrue();
                    }
                    finally { revisao!.Close(); }
                    await EsperarAsync(() => !revisao!.IsVisible);
                }
                var revisada = RevisarAsync();
                combinar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await revisada;
            });
        });
        repo.Rodar("rev-parse", "HEAD").Should().Be(head);
    }

    [Fact]
    public void Reflog_exibe_as_acoes_do_commit_selecionado_e_o_explorador_usa_seta_para_navegar()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("pedido.txt", "ajuste\n", "Ajustar pedido");

        ComServicos(async servicos =>
        {
            var explorador = servicos.GetRequiredService<JanelaExploradorGit>();
            explorador.Receber(new PedidoExploradorGit(repo.ComoProjeto()));
            var navegar = (Pilula)explorador.FindName("NavegarRevisao");
            navegar.Icone.Should().Be(SymbolRegular.ArrowRight24);

            explorador.Receber(new PedidoExploradorGit(repo.ComoProjeto(), Reflog: true));
            await ComJanela(explorador, async () =>
            {
                var entradas = (ListBox)explorador.FindName("Entradas");
                var detalhes = (FrameworkElement)explorador.FindName("DetalhesReflog");
                for (var i = 0; i < 100 && entradas.Items.Count == 0; i++) await Task.Delay(25);
                entradas.Items.Count.Should().BeGreaterThan(0);
                detalhes.IsVisible.Should().BeFalse();
                entradas.SelectedIndex = 0;
                detalhes.IsVisible.Should().BeTrue();
                var selecionada = detalhes.DataContext.Should().BeOfType<EntradaDoReflog>().Subject;
                selecionada.Descricao.Should().Contain("Ajustar pedido");
                selecionada.Data.Should().NotBeNull("a data vem da movimentação do reflog");
                var busca = (TextBox)explorador.FindName("BuscaReflog");
                busca.Text = selecionada.Hash;
                entradas.Items.Cast<EntradaDoReflog>().Should().OnlyContain(e => e.Hash == selecionada.Hash);
                ((DatePicker)explorador.FindName("DataReflog")).SelectedDate = selecionada.Data!.Value.Date.AddDays(1);
                entradas.Items.Count.Should().Be(0);
                detalhes.IsVisible.Should().BeFalse();
            });
        });
    }

    [Fact]
    public void Bisect_registra_teste_e_exibe_o_primeiro_commit_ruim_no_mesmo_painel()
    {
        using var repo = RepositorioDescartavel.Criar();
        var bom = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("a.txt", "a\n", "Ainda funciona");
        repo.Commitar("b.txt", "b\n", "Introduz problema");
        ComServicos(async servicos =>
        {
            var janela = servicos.GetRequiredService<JanelaDeBisect>();
            janela.Receber(repo.ComoProjeto());
            await ComJanela(janela, async () =>
            {
                var iniciar = (Button)janela.FindName("Comecar");
                await EsperarAsync(() => iniciar.IsVisible && iniciar.IsEnabled);
                ((CampoComSugestoes)janela.FindName("Boa")).Text = bom;
                iniciar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var etapa = (TextBlock)janela.FindName("Etapa");
                var funcionou = Visuais.Descendentes(janela).OfType<Pilula>().Single(b => b.Texto == "Funcionou");
                await EsperarAsync(() => etapa.IsVisible && funcionou.IsEnabled && funcionou.IsVisible);
                ((TextBlock)janela.FindName("Assunto")).Text.Should().Be("Ainda funciona");
                funcionou.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await EsperarAsync(() => etapa.Text == "Primeiro commit com o problema");
                ((TextBlock)janela.FindName("Assunto")).Text.Should().Be("Introduz problema");
                funcionou.IsVisible.Should().BeFalse();
            });
        });
    }

    [Fact]
    public void Worktrees_aplicam_o_bloqueio_com_motivo_a_pasta_selecionada_e_atualizam_as_acoes()
    {
        using var repo = RepositorioDescartavel.Criar();
        var vinculada = Path.Combine(repo.Raiz, "worktree vinculada");
        repo.Rodar("worktree", "add", "-b", "feature/worktree", vinculada);
        File.WriteAllText(Path.Combine(vinculada, "novo.txt"), "x");
        ComServicos(async servicos =>
        {
            var janela = servicos.GetRequiredService<JanelaDeWorktrees>();
            janela.Receber(repo.ComoProjeto());
            await ComJanela(janela, async () =>
            {
                var lista = (ListBox)janela.FindName("Pastas");
                var bloquear = (Pilula)janela.FindName("Bloquear");
                var remover = (Pilula)janela.FindName("Remover");
                await EsperarAsync(() => lista.Items.Count == 2 && ((Pilula)janela.FindName("Atualizar")).IsEnabled);
                bloquear.Visibility.Should().NotBe(Visibility.Visible, "a pasta principal é selecionada primeiro e não se bloqueia");
                var linha = lista.Items.Cast<LinhaDeWorktree>().Single(w => !w.Principal);
                linha.Etiquetas.Select(e => e.Texto).Should().Contain("1 alterado");
                lista.SelectedItem = linha;
                bloquear.IsEnabled.Should().BeTrue();
                remover.IsEnabled.Should().BeTrue();
                await janela.BloquearAsync("build rodando");
                await EsperarAsync(() => bloquear.Texto == "Desbloquear" && bloquear.IsEnabled);
                remover.IsEnabled.Should().BeFalse();
                var bloqueada = lista.SelectedItem.Should().BeOfType<LinhaDeWorktree>().Which;
                bloqueada.Branch.Should().Be("feature/worktree");
                bloqueada.Worktree.MotivoDoBloqueio.Should().Be("build rodando");
                bloqueada.Aviso.Should().Contain("build rodando");
            });
        });
    }

    [Fact]
    public void Stash_aplica_so_a_entrada_selecionada_independente_das_caixas_marcadas()
    {
        using var repo = RepositorioDescartavel.Criar();
        File.WriteAllText(Path.Combine(repo.Caminho, "local.txt"), "mudança");
        repo.Rodar("stash", "push", "-u", "-m", "Mudança");
        var projeto = repo.ComoProjeto();
        ComServicos(async servicos =>
        {
            var entradas = await servicos.GetRequiredService<StashPopEmLote>().ListarAsync([projeto]);
            var real = entradas.Should().ContainSingle().Which;
            real.InstanteUnix.GetValueOrDefault().Should().BePositive();
            var janela = servicos.GetRequiredService<JanelaDeStashPop>();
            janela.Receber(new PedidoDeStashPop([real with { Hash = "outro", Mensagem = "Outra", InstanteUnix = real.InstanteUnix - 1 }, real], true, [projeto]));
            await ComJanela(janela, async () =>
            {
                var lista = (ListBox)janela.FindName("Lista");
                var arquivos = (ListBox)janela.FindName("Arquivos");
                await EsperarAsync(() => arquivos.Items.Count > 0);
                var ordem = (ComboBox)janela.FindName("Ordem");
                ordem.SelectedIndex = 1;
                ((LinhaDeStashPop)lista.Items[0]).Entrada.Hash.Should().Be("outro");
                lista.SelectedIndex.Should().Be(1);
                ordem.SelectedIndex = 0;
                ((LinhaDeStashPop)lista.Items[1]).Marcado = true;
                var busca = (CampoDeBusca)janela.FindName("Busca");
                busca.Text = "mudanca";
                lista.Items.Count.Should().Be(1);
                ((TextBlock)janela.FindName("Marcacao")).Text.Should().Contain("1 fora da busca");
                ((Pilula)janela.FindName("AplicarSelecionado")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var resultado = janela.Resultado.Should().BeOfType<OpcoesDeStashPop>().Subject;
                resultado.Itens.Should().Equal(real);
                resultado.Manter.Should().BeTrue();
                await EsperarAsync(() => !janela.IsVisible);
            });
        });
    }

    static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 200 && !condicao(); i++) await Task.Delay(25);
        condicao().Should().BeTrue();
    }

    static void ComServicos(Func<IServiceProvider, Task> verificar)
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-janelas-git-");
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
