using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using GitStation.Core.Historico;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Busca_compartilhada_abre_na_previa_do_historico(bool porLinhas)
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("pedido.txt", "início\nvalor antigo\nfim\n", "Antes");
        repo.Commitar("pedido.txt", "início\nvalor novo\nfim\n", "Depois");
        var revisao = repo.Rodar("rev-parse", "HEAD");
        Rodar(async () =>
        {
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados")));
            var janela = servicos.GetRequiredService<JanelaHistoricoDoArquivo>();
            janela.Receber(new PedidoDeArquivoGit(repo.ComoProjeto(), revisao, "pedido.txt", Trecho: porLinhas ? new(2, 2) : null));
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo is not null);
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, "#diff .modified-in-monaco-diff-editor");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Busca_compartilhada_abre_no_diff_integrado()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "valor novo\n");
        Rodar(async () =>
        {
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).Criar(repo.Caminho);
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo is not null);
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, "#diff .modified-in-monaco-diff-editor");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public async Task Busca_compartilhada_abre_no_resultado_do_conflito()
    {
        if (SemNavegador()) return;
        using var repo = RepositorioDescartavel.Criar();
        repo.Rodar("checkout", "develop");
        repo.Commitar("README.md", "valor que vem\n", "Altera no develop");
        repo.Rodar("checkout", "main");
        repo.Commitar("README.md", "valor atual\n", "Altera no main");
        var git = GitDeTeste.Criar();
        var merge = await git.ExecutarBrutoAsync(Git.Em(repo.Caminho).Comando("merge").Argumento("develop"));
        merge.Sucesso.Should().BeFalse();
        Rodar(async () =>
        {
            var janela = new JanelaConflito.Fabrica(new ServicoConflito(git)).Criar(repo.Caminho);
            AbrirJanelaDeBusca(janela);
            try
            {
                await EsperarAsync(() => janela.Monaco.Arquivo is not null);
                await ConferirBuscaCompartilhadaAsync(janela, janela.Monaco.AvaliarAsync, "#resultado");
            }
            finally { janela.Close(); }
        });
    }

    static void AbrirJanelaDeBusca(Window janela)
    {
        (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
        janela.Show();
    }

    static async Task ConferirBuscaCompartilhadaAsync(Window janela, Func<string, Task<string>> avaliar, string editor)
    {
        await EsperarAsync(() => janela.InputBindings.OfType<KeyBinding>().Any(k => k.Key == Key.F && k.Command.CanExecute(null)));
        var atalho = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F && k.Modifiers == ModifierKeys.Control);
        var botao = Visuais.Descendentes(janela).OfType<Pilula>().Single(b => b.Texto == "Buscar no texto");
        botao.IsVisible.Should().BeTrue();
        atalho.Command.Execute(null);
        var campo = $"{editor} .find-widget.visible .find-part :is(input, textarea)";
        await EsperarElementoAsync(avaliar, campo);
        await avaliar($"document.querySelector('{editor} .find-widget .codicon-widget-close').click()");
        botao.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await EsperarElementoAsync(avaliar, campo);
        await avaliar($"document.querySelector('{editor} .find-widget .codicon-widget-close').click()");
        (await avaliar("window.dispatchEvent(new KeyboardEvent('keydown', { key: 'f', ctrlKey: true, cancelable: true }))")).Should().Be("false");
        await EsperarElementoAsync(avaliar, campo);
        await ConferirFonteCompartilhadaAsync(janela, avaliar, editor);
    }

    internal static async Task ConferirFonteCompartilhadaAsync(Window janela, Func<string, Task<string>> avaliar, string editor)
    {
        var fonte = $"parseFloat(getComputedStyle(document.querySelector('{editor} .view-lines')).fontSize)";
        await EsperarElementoAsync(avaliar, $"{editor} .view-lines");
        var inicial = System.Text.Json.JsonSerializer.Deserialize<int>(await avaliar(fonte));
        var aumentar = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.OemPlus && k.Modifiers == ModifierKeys.Control);
        aumentar.Command.CanExecute(null).Should().BeTrue();
        aumentar.Command.Execute(null);
        await EsperarFonteAsync(inicial + 1);

        var diminuir = Visuais.Descendentes(janela).OfType<Pilula>().Single(b => b.Texto == "Diminuir fonte");
        diminuir.IsVisible.Should().BeTrue();
        diminuir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await EsperarFonteAsync(inicial);
        diminuir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await EsperarFonteAsync(inicial - 1);

        var restaurar = janela.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.D0 && k.Modifiers == ModifierKeys.Control);
        restaurar.Command.Execute(null);
        await EsperarFonteAsync(inicial);

        async Task EsperarFonteAsync(int tamanho)
        {
            using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (System.Text.Json.JsonSerializer.Deserialize<int>(await avaliar(fonte)) != tamanho) await Task.Delay(50, prazo.Token);
        }
    }

    static async Task EsperarElementoAsync(Func<string, Task<string>> avaliar, string seletor)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (await avaliar($"!!document.querySelector('{seletor}')") != "true") await Task.Delay(50, prazo.Token);
    }
}
