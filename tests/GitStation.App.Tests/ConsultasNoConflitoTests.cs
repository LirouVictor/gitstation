using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>Blame e histórico do arquivo em cada painel de cima do editor de conflito, e as janelas que abrem por cima dele.</summary>
public sealed class ConsultasNoConflitoTests
{
    static readonly LadosConflito Merge = new()
    {
        Operacao = "merge", TituloAtual = "develop", TituloEntrando = "feature/x", RevisaoEntrando = "MERGE_HEAD",
    };

    [Fact]
    public void Cada_painel_de_cima_pede_o_blame_e_o_historico_na_revisao_do_seu_lado()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new PainelConflitoMonaco();
            var blames = new List<ConsultaDoConflito>();
            var historicos = new List<ConsultaDoConflito>();
            painel.PediuBlame += blames.Add;
            painel.PediuHistorico += historicos.Add;
            painel.Mostrar(Conflito(), "UU");

            foreach (var botao in new[] { painel.BlameAtual, painel.HistoricoAtual, painel.BlameEntrando, painel.HistoricoEntrando })
                botao.IsEnabled.Should().BeTrue();
            Clicar(painel.BlameAtual);
            Clicar(painel.BlameEntrando);
            Clicar(painel.HistoricoEntrando);

            blames.Should().Equal(new ConsultaDoConflito("HEAD", "src/Pedido.java", "develop"), new ConsultaDoConflito("MERGE_HEAD", "src/Pedido.java", "feature/x"));
            historicos.Should().Equal(new ConsultaDoConflito("MERGE_HEAD", "src/Pedido.java", "feature/x"));
            painel.BlameEntrando.ToolTip.Should().Be("Blame · feature/x (MERGE_HEAD)");
        });
    }

    [Fact]
    public void Lado_sem_o_arquivo_desativa_os_botoes_e_explica_na_dica()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new PainelConflitoMonaco();
            painel.Mostrar(Conflito(), "UA");

            painel.BlameAtual.IsEnabled.Should().BeFalse();
            painel.HistoricoAtual.IsEnabled.Should().BeFalse();
            painel.BlameEntrando.IsEnabled.Should().BeTrue();
            ((string)painel.BlameAtual.ToolTip).Should().StartWith("develop não tem este arquivo (criado de um lado)");
            System.Windows.Controls.ToolTipService.GetShowOnDisabled(painel.BlameAtual).Should().BeTrue();
        });
    }

    [Fact]
    public void Editor_de_conflito_abre_blame_e_historico_com_o_lado_no_pedido()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var janelas = new JanelasFalsas();
            var janela = new JanelaConflito.Fabrica(new ServicoConflito(GitDeTeste.Criar()), janelas: janelas).Criar(repo.Caminho);
            try
            {
                janela.Monaco.Mostrar(Conflito(), "UU");
                Clicar(janela.Monaco.BlameEntrando);
                Clicar(janela.Monaco.HistoricoAtual);

                janelas.Abertas.Select(a => a.Id).Should().Equal(JanelaBlame.Id, JanelaHistoricoDoArquivo.Id);
                var blame = (PedidoDeArquivoGit)janelas.Abertas[0].Parametro!;
                (blame.Revisao, blame.Caminho, blame.Lado, blame.Projeto.Caminho).Should().Be(("MERGE_HEAD", "src/Pedido.java", "feature/x", repo.Caminho));
                ((PedidoDeArquivoGit)janelas.Abertas[1].Parametro!).Revisao.Should().Be("HEAD");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Janela_presa_atras_de_um_modal_nao_e_reaproveitada()
    {
        WpfDeTeste.Executar(() =>
        {
            var janela = new Window { Style = new Style(typeof(Window)), Width = 200, Height = 150, Left = -3000, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            try
            {
                janela.Show();
                ServicoDeJanelas.Alcancavel(janela).Should().BeTrue();
                // O que o ShowDialog faz com as outras janelas: desliga no Win32, e o IsEnabled do WPF continua verdadeiro.
                EnableWindow(new WindowInteropHelper(janela).Handle, false);
                janela.IsEnabled.Should().BeTrue();
                ServicoDeJanelas.Alcancavel(janela).Should().BeFalse();
            }
            finally
            {
                EnableWindow(new WindowInteropHelper(janela).Handle, true);
                janela.Close();
            }
        });
    }

    [Fact]
    public void Conflito_minimizado_aguarda_fechamento_e_deixa_abrir_historicos_independentes()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var principal = new Window { Style = new Style(typeof(Window)) };
            var app = Application.Current;
            var principalAnterior = app.MainWindow;
            app.MainWindow = principal;
            using var servicos = new ServiceCollection().AddTransient<JanelaDeConsultaTeste>().BuildServiceProvider();
            var janelas = new ServicoDeJanelas(servicos, [new("historico", typeof(JanelaDeConsultaTeste), Independente: true, PermiteVarias: true)]);
            var fabrica = new JanelaConflito.Fabrica(new ServicoConflito(GitDeTeste.Criar()));
            JanelaConflito? conflito = null;
            try
            {
                principal.Show();
                var resolucao = fabrica.AbrirAsync(repo.Caminho, principal);
                conflito = app.Windows.OfType<JanelaConflito>().Single();
                conflito.WindowState = WindowState.Minimized;

                janelas.Abrir("historico", "main");
                janelas.Abrir("historico", "feature");

                conflito.WindowState.Should().Be(WindowState.Minimized);
                conflito.ShowInTaskbar.Should().BeTrue();
                principal.WindowState.Should().Be(WindowState.Normal);
                ServicoDeJanelas.Alcancavel(principal).Should().BeTrue();
                app.Windows.OfType<JanelaDeConsultaTeste>().Select(j => j.Title).Should().BeEquivalentTo(new[] { "main", "feature" });
                resolucao.IsCompleted.Should().BeFalse();

                var reabertura = fabrica.AbrirAsync(repo.Caminho, principal);
                app.Windows.OfType<JanelaConflito>().Should().ContainSingle().Which.Should().BeSameAs(conflito);
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                conflito.WindowState.Should().NotBe(WindowState.Minimized);
                conflito.Close();
                await Task.WhenAll(resolucao, reabertura);
            }
            finally
            {
                conflito?.Close();
                janelas.Fechar("historico");
                janelas.Fechar("historico");
                app.MainWindow = principalAnterior;
                principal.Close();
            }
        });
    }

    sealed class JanelaDeConsultaTeste : Window, IJanelaComParametro
    {
        public JanelaDeConsultaTeste() => Style = new Style(typeof(Window));

        public void Receber(object? parametro) => Title = (string)parametro!;
    }

    static ArquivoEmConflito Conflito()
    {
        var marca = JuncaoConflito.TamanhoDoMarcador;
        string[] saida = ["a", new string('<', marca) + " atual", "MAIN", new string('|', marca) + " base", "b", new string('=', marca), "OUTRA", new string('>', marca) + " outra", "c"];
        var bytes = Encoding.UTF8.GetBytes("a\nMAIN\nc\n");
        return new ArquivoEmConflito("src/Pedido.java", ["a", "MAIN", "c"], ["a", "OUTRA", "c"], ["a", "b", "c"], JuncaoConflito.Ler(saida), FormatoArquivo.De(bytes), Merge);
    }

    static void Clicar(Pilula botao) => botao.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnableWindow(IntPtr janela, [MarshalAs(UnmanagedType.Bool)] bool habilitar);
}
