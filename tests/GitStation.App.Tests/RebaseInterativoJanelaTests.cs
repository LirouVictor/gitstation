using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Modulos.RebaseInterativo;
using GitStation.Core.Armazenamento;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes.RebaseInterativo;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class RebaseInterativoJanelaTests
{
    [Fact]
    public void Rebase_minimizado_permite_consultar_historico_e_reabrir_o_mesmo_plano()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        var primeiro = repo.Rodar("rev-parse", "HEAD");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComServicosDoRebase(repo, async servicos =>
        {
            var acoes = servicos.GetRequiredService<AcoesGitAvancadas>();
            var janelas = servicos.GetRequiredService<IServicoDeJanelas>();
            var projeto = repo.ComoProjeto();
            var principal = new Window { Style = new Style(typeof(Window)) };
            principal.Show();
            var fluxo = acoes.RebaseAsync(projeto, primeiro);
            try
            {
                await EsperarAsync(() => Application.Current.Windows.OfType<JanelaRebaseInterativo>().Any(j => j.IsVisible));
                var rebase = Application.Current.Windows.OfType<JanelaRebaseInterativo>().Single(j => j.IsVisible);
                rebase.Lista.SelectedIndex = 1;
                rebase.AplicarAcao(AcaoDoPasso.Drop);
                rebase.WindowState = WindowState.Minimized;

                rebase.ShowInTaskbar.Should().BeTrue();
                rebase.Owner.Should().BeNull();
                ServicoDeJanelas.Alcancavel(principal).Should().BeTrue();
                janelas.Abrir(CherryPickModulo.JanelaDeConsulta, projeto);
                Application.Current.Windows.OfType<JanelaCherryPick>().Should().ContainSingle(j => j.IsVisible);
                rebase.WindowState.Should().Be(WindowState.Minimized);
                fluxo.IsCompleted.Should().BeFalse();

                await acoes.RebaseAsync(projeto, primeiro);
                await EsperarAsync(() => rebase.WindowState != WindowState.Minimized);
                Application.Current.Windows.OfType<JanelaRebaseInterativo>().Should().ContainSingle(j => j.IsVisible);
                rebase.Linhas[1].Passo.Acao.Should().Be(AcaoDoPasso.Drop);
            }
            finally
            {
                janelas.Fechar(CherryPickModulo.JanelaDeConsulta);
                janelas.Fechar(JanelaRebaseInterativo.Id);
                principal.Close();
                await fluxo;
            }
        });
    }

    [Fact]
    public void Plano_aplica_autosquash_troca_acoes_desfaz_e_confere_o_texto()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        repo.Commitar("a.txt", "a2\n", "fixup! Primeiro");
        ComJanelaDoRebase(repo, "HEAD~3", async janela =>
        {
            janela.Linhas.Select(l => (l.Passo.Acao, l.Commit!.Assunto)).Should().Equal(
                (AcaoDoPasso.Pick, "Primeiro"), (AcaoDoPasso.Fixup, "fixup! Primeiro"), (AcaoDoPasso.Pick, "Segundo"));
            janela.Finais.Items.Count.Should().Be(2);

            janela.Autosquash.IsChecked = false;
            janela.Autosquash.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.Linhas.Select(l => l.Commit!.Assunto).Should().Equal("Primeiro", "Segundo", "fixup! Primeiro");
            janela.Linhas.Should().OnlyContain(l => l.Passo.Acao == AcaoDoPasso.Pick);

            janela.Lista.SelectedIndex = 0;
            janela.AplicarAcao(AcaoDoPasso.Squash);
            janela.Iniciar.IsEnabled.Should().BeFalse("o plano não pode começar com squash");
            janela.Desfazer.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.Iniciar.IsEnabled.Should().BeTrue();

            janela.Lista.SelectedIndex = 1;
            janela.Mover(-1);
            janela.Linhas[0].Commit!.Assunto.Should().Be("Segundo");
            janela.Lista.SelectedItem.Should().BeSameAs(janela.Linhas[0]);

            janela.AbaTexto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.NaAbaDeTexto.Should().BeTrue();
            janela.TextoDoPlano.Text = "pick 0000000 Não existe\n";
            // O hash que não é do plano é procurado no git (pode ser de outra branch): a volta para a lista espera essa busca.
            janela.AbaLista.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await EsperarAsync(() => janela.ErroDoTexto.Visibility == Visibility.Visible);
            janela.NaAbaDeTexto.Should().BeTrue("texto errado não volta para a lista");
            janela.MensagemDoErroDoTexto.Text.Should().Contain("1");

            janela.TextoDoPlano.Text = janela.Editor!.Texto;
            janela.AbaLista.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await EsperarAsync(() => !janela.NaAbaDeTexto);
        });
    }

    [Fact]
    public void Execucao_aplica_reword_com_backup_e_devolve_o_resumo()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComJanelaDoRebase(repo, "HEAD~2", async janela =>
        {
            var segundo = janela.Linhas[1].Commit!.Hash;
            janela.Lista.SelectedIndex = 1;
            janela.AplicarAcao(AcaoDoPasso.Reword);
            janela.Editor!.DefinirMensagem(segundo, "Segundo, com mensagem nova");
            janela.Iniciar.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await EsperarAsync(() => janela.Situacao == SituacaoDoRebase.Concluido);

            (await Git(repo, "log", "-1", "--format=%s")).Should().Be("Segundo, com mensagem nova");
            (await Git(repo, "for-each-ref", "--format=%(refname:short)", "refs/heads/backup/")).Should().Contain("-rebase-");
            janela.Resultado.Should().BeOfType<string>().Which.Should().Contain(Textos.Ler("RebaseConcluidoTitulo"));
            janela.Principal.Content.Should().Be(Textos.Ler("Fechar"));
        });
    }

    [Fact]
    public void Execucao_para_em_editar_e_segue_sem_alterar()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        var antes = repo.Rodar("log", "--format=%s", "-2");
        ComJanelaDoRebase(repo, "HEAD~2", async janela =>
        {
            janela.Lista.SelectedIndex = 0;
            janela.AplicarAcao(AcaoDoPasso.Edit);
            janela.Iniciar.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await EsperarAsync(() => janela.Situacao == SituacaoDoRebase.Editar);
            janela.Principal.Content.Should().Be(Textos.Ler("RebaseSalvarEContinuar"));
            janela.Secundario.Visibility.Should().Be(Visibility.Visible);
            await EsperarAsync(() => janela.Arquivos.Items.Count == 1);

            janela.Secundario.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await EsperarAsync(() => janela.Situacao == SituacaoDoRebase.Concluido);
            (await Git(repo, "log", "--format=%s", "-2")).Should().Be(antes);
            // Só o índice: o git do app segue o core.autocrlf do sistema e o dos testes não, então a pasta difere em CRLF.
            (await Git(repo, "diff", "--cached", "--name-only")).Should().BeEmpty();
        });
    }

    [Fact]
    public void Trocar_de_commit_com_o_mesmo_arquivo_troca_o_diff()
    {
        using var repo = RepositorioDescartavel.Criar();
        // Os dois commits modificam o mesmo arquivo: na lista de arquivos, as duas linhas são iguais.
        repo.Commitar("a.txt", "a0\n", "Base");
        repo.Commitar("a.txt", "a1\n", "Primeiro");
        repo.Commitar("a.txt", "a2\n", "Segundo");
        ComJanelaDoRebase(repo, "HEAD~2", async janela =>
        {
            janela.Lista.SelectedIndex = 0;
            await EsperarAsync(() => janela.Monaco.CabecalhoDir.Text.Contains(janela.Linhas[0].Curto, StringComparison.Ordinal));
            var web = janela.Monaco.Area.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().Single();
            await EsperarAsync(() => web.IsVisible);
            var aviso = janela.MostrarDialogoAsync(host => new Wpf.Ui.Controls.ContentDialog(host) { CloseButtonText = "OK" });
            web.Visibility.Should().Be(Visibility.Hidden);
            await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            janela.DialogoAberto!.Hide();
            await aviso;
            web.Visibility.Should().Be(Visibility.Visible);
            janela.Lista.SelectedIndex = 1;
            await EsperarAsync(() => janela.Monaco.CabecalhoDir.Text.Contains(janela.Linhas[1].Curto, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Texto_aceita_commit_de_outra_branch_e_a_linha_mostra_de_onde_veio()
    {
        using var repo = RepositorioDescartavel.Criar();
        var branch = repo.Rodar("branch", "--show-current");
        repo.Rodar("checkout", "-q", "-b", "outra");
        repo.Commitar("x.txt", "x\n", "Da outra");
        repo.Rodar("checkout", "-q", branch);
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComJanelaDoRebase(repo, "HEAD~2", async janela =>
        {
            janela.AbaTexto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.InserirCommit.IsEnabled.Should().BeFalse("no texto, o commit de fora entra pela linha");
            janela.TextoDoPlano.Text = janela.Editor!.Texto + "pick outra\n";
            (await janela.VoltarDoTextoAsync()).Should().BeTrue(janela.MensagemDoErroDoTexto.Text);

            janela.Linhas.Select(l => (l.Commit!.Assunto, l.DeFora)).Should().Equal(("Primeiro", false), ("Segundo", false), ("Da outra", true));
            janela.Linhas[2].Procedencia.Should().Be(Textos.Formatar("RebaseDeOrigem", "outra"));
            janela.ContagemFinal.Text.Should().Be("2 → 3");
            janela.Iniciar.IsEnabled.Should().BeTrue();
            janela.InserirCommit.IsEnabled.Should().BeTrue();

            janela.Lista.SelectedIndex = 2;
            janela.RemoverOuDescartar();
            janela.Linhas.Should().HaveCount(2, "o commit de fora sai do plano sem drop");
            janela.Lista.SelectedIndex = 0;
            janela.RemoverOuDescartar();
            janela.Linhas[0].Passo.Acao.Should().Be(AcaoDoPasso.Drop, "o commit da branch fica, marcado para descartar");
        });
    }

    [Fact]
    public void Ampliar_diff_recolhe_o_plano_e_a_aba_de_texto_volta_com_ele()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "a\n", "Primeiro");
        repo.Commitar("b.txt", "b\n", "Segundo");
        ComJanelaDoRebase(repo, "HEAD~2", async janela =>
        {
            janela.AmpliarDiff.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            janela.DiffAmpliado.Should().BeTrue();
            janela.ColunaDaLista.ActualWidth.Should().Be(0);
            janela.ColunaComoFica.ActualWidth.Should().Be(0);
            janela.PainelDaLista.IsEnabled.Should().BeFalse();
            janela.AmpliarDiff.Texto.Should().Be(Textos.Ler("RebaseMostrarPlano"));

            janela.AmpliarDiff.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.DiffAmpliado.Should().BeFalse();
            janela.PainelDaLista.IsEnabled.Should().BeTrue();

            janela.DefinirDiffAmpliado(true);
            janela.AbaTexto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.NaAbaDeTexto.Should().BeTrue();
            janela.DiffAmpliado.Should().BeFalse();
        });
    }

    static void ComJanelaDoRebase(RepositorioDescartavel repo, string baseDoRebase, Func<JanelaRebaseInterativo, Task> verificar)
    {
        ComServicosDoRebase(repo, async servicos =>
        {
            var previa = await servicos.GetRequiredService<PreparoDoRebase>().PrepararAsync(repo.Caminho, baseDoRebase);
            previa.EhOk.Should().BeTrue(previa.EhOk ? "" : previa.Erro.Causa);
            var janela = servicos.GetRequiredService<JanelaRebaseInterativo>();
            janela.Receber(new PedidoDoRebaseInterativo(repo.ComoProjeto(), previa.Valor));
            janela.ShowActivated = janela.ShowInTaskbar = false;
            janela.WindowStartupLocation = WindowStartupLocation.Manual;
            janela.Left = -3000;
            janela.Show();
            try
            {
                await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await verificar(janela);
            }
            finally { if (janela.IsVisible) janela.Close(); }
        });
    }

    static void ComServicosDoRebase(RepositorioDescartavel repo, Func<IServiceProvider, Task> verificar)
    {
        // O git do app usa a configuração da máquina: no CI não há nome e e-mail globais para criar commits.
        repo.Rodar("config", "user.name", "Teste");
        repo.Rodar("config", "user.email", "teste@gitstation.local");
        var dados = Directory.CreateTempSubdirectory("gitstation-rebase-janela-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            // O diff do commit abre o Monaco: navegador numa pasta de teste, nunca na do usuário.
            AmbienteMonaco.PastaDoNavegador ??= Path.Combine(Path.GetTempPath(), "gitstation-testes-webview2");
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                try { await verificar(servicos); }
                finally
                {
                    // Leituras de diff em curso (git na pasta do repositório) terminam antes de apagar o repositório.
                    await Task.Delay(800);
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

    /// <summary>O git do repositório de teste espera de forma síncrona: fora da thread da tela, para não travar o Dispatcher.</summary>
    static Task<string> Git(RepositorioDescartavel repo, params string[] args) => Task.Run(() => repo.Rodar(args));

    static async Task EsperarAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 1200 && !condicao(); i++) await Task.Delay(25);
        condicao().Should().BeTrue(string.Join(" | ", Application.Current.Windows.OfType<Window>().Select(j => j.Title + ":" + j.GetType().Name)));
    }
}
