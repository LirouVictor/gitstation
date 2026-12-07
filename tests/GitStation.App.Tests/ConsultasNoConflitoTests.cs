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
    public void Minimizar_o_conflito_minimiza_a_principal_e_leva_a_decisao_junto()
    {
        WpfDeTeste.Executar(() =>
        {
            Window Fora() => new() { Style = new Style(typeof(Window)), Width = 200, Height = 150, Left = -3000, Top = 0, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            var principal = Fora();
            var decisao = Fora();
            var conflito = Fora();
            try
            {
                principal.Show();
                ServicoDeJanelas.CentralizarNaDona(decisao, principal, modal: true);
                decisao.WindowStartupLocation = WindowStartupLocation.Manual;
                decisao.Show();
                ServicoDeJanelas.CentralizarNaDona(conflito, decisao, modal: true);
                conflito.WindowStartupLocation = WindowStartupLocation.Manual;
                conflito.Show();

                conflito.WindowState = WindowState.Minimized;

                principal.WindowState.Should().Be(WindowState.Minimized, "a dona de tudo minimiza e esconde a decisão e o conflito junto");
                decisao.WindowState.Should().Be(WindowState.Normal);
                conflito.WindowState.Should().Be(WindowState.Normal, "ao restaurar a principal, os dois voltam por cima dela");
            }
            finally
            {
                conflito.Close();
                decisao.Close();
                principal.Close();
            }
        });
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
