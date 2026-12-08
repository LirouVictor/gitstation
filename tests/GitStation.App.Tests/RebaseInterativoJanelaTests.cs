using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Modulos.RebaseInterativo;
using GitStation.Core.Armazenamento;
using GitStation.Core.Operacoes.RebaseInterativo;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class RebaseInterativoJanelaTests
{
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
            janela.AbaLista.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.NaAbaDeTexto.Should().BeTrue("texto errado não volta para a lista");
            janela.ErroDoTexto.Visibility.Should().Be(Visibility.Visible);
            janela.MensagemDoErroDoTexto.Text.Should().Contain("1");

            janela.TextoDoPlano.Text = janela.Editor!.Texto;
            janela.AbaLista.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            janela.NaAbaDeTexto.Should().BeFalse();
            await Task.CompletedTask;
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
                finally
                {
                    if (janela.IsVisible) janela.Close();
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
