using System.IO;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Inicializacao;
using GitStation.App.Modulos.Configuracoes;
using GitStation.App.Modulos.Instalacoes;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Atualizacao;
using GitStation.Core.Operacoes;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>
/// O caminho inteiro de "Atualizar" até o instalador ser chamado, com as janelas reais do app abertas: na 0.2.38 a própria
/// tela de Configurações, que mostra o progresso, vetava o fechamento e nenhuma atualização instalava.
/// </summary>
public sealed class AtualizacaoComJanelasAbertasTests
{
    const string Nova = "0.2.39";

    [Fact]
    public void Sem_janelas_abertas_instala()
    {
        Rodar(async (cenario, _) =>
        {
            await cenario.Modelo.InstalarVersaoAsync(Nova);

            cenario.Gerente.Aplicada.Should().Be(Nova);
            cenario.Modelo.Erro.Should().BeEmpty();
        });
    }

    [Fact]
    public void Configuracoes_mostrando_o_progresso_fecham_e_instalam()
    {
        Rodar(async (cenario, servicos) =>
        {
            var janela = AbrirConfiguracoes(cenario, servicos);

            await cenario.Modelo.InstalarVersaoAsync(Nova);

            cenario.Modelo.Erro.Should().BeEmpty();
            cenario.Gerente.Aplicada.Should().Be(Nova);
            PresentationSource.FromVisual(janela).Should().BeNull("o atualizador fechou a janela das Configurações");
        });
    }

    [Fact]
    public void Janela_sobre_mostrando_o_progresso_fecha_e_instala()
    {
        Rodar(async (cenario, servicos) =>
        {
            var janela = new JanelaSobre(servicos.GetRequiredService<ContextoDeJanela>(), cenario.Modelo);
            Mostrar(janela);

            await cenario.Modelo.InstalarVersaoAsync(Nova);

            cenario.Gerente.Aplicada.Should().Be(Nova);
            PresentationSource.FromVisual(janela).Should().BeNull();
        });
    }

    [Fact]
    public void Diff_sem_edicao_fecha_e_instala()
    {
        Rodar(async (cenario, servicos) =>
        {
            var diff = new JanelaQueVeta(servicos.GetRequiredService<ContextoDeJanela>(), vetar: false) { Title = "Diff" };
            Mostrar(diff);
            AbrirConfiguracoes(cenario, servicos);

            await cenario.Modelo.InstalarVersaoAsync(Nova);

            cenario.Gerente.Aplicada.Should().Be(Nova);
            PresentationSource.FromVisual(diff).Should().BeNull();
        });
    }

    [Fact]
    public void Janela_com_edicao_nomeia_a_janela_e_deixa_instalar_mesmo_assim()
    {
        Rodar(async (cenario, servicos) =>
        {
            // Diff e conflito com edição cancelam o Closing e perguntam depois; uma JanelaBase ocupada veta pelo PodeFechar.
            var configuracoes = AbrirConfiguracoes(cenario, servicos);
            var diff = new Window { Title = "Diff de Pedido.java", Left = -3000, ShowActivated = false, Style = new Style(typeof(Window)) };
            diff.Closing += (_, e) => e.Cancel = true;
            var conflito = new JanelaQueVeta(servicos.GetRequiredService<ContextoDeJanela>(), vetar: true) { Title = "Conflito" };
            try
            {
                diff.Show();
                Mostrar(conflito);

                await cenario.Modelo.InstalarVersaoAsync(Nova);

                cenario.Gerente.Aplicada.Should().BeNull("a janela com edição não fechou");
                cenario.Modelo.Erro.Should().Contain("Diff de Pedido.java").And.Contain("mesmo assim");
                cenario.Modelo.PodeInstalarMesmoAssim.Should().BeTrue();
                cenario.Modelo.PodeAtualizar.Should().BeTrue("dá para tentar de novo depois de salvar");
                cenario.Modelo.PermiteFechar.Should().BeTrue("a tela voltou ao repouso");
                PresentationSource.FromVisual(configuracoes).Should().BeNull("as Configurações fecharam antes da janela que vetou");

                cenario.Gerente.Fechamentos = 0;
                await cenario.Modelo.InstalarMesmoAssimCommand.ExecuteAsync(null);

                cenario.Gerente.Aplicada.Should().Be(Nova);
                cenario.Gerente.Fechamentos.Should().Be(0, "instalar mesmo assim não depende de fechar as janelas");
            }
            finally
            {
                conflito.Vetar = false;
                diff.Closing += (_, e) => e.Cancel = false;
                diff.Close();
                conflito.Close();
            }
        });
    }


    static JanelaDeConfiguracoes AbrirConfiguracoes(Cenario cenario, ServiceProvider servicos)
    {
        var janela = new JanelaDeConfiguracoes(servicos.GetRequiredService<ContextoDeJanela>(),
            servicos.GetRequiredService<ConfiguracoesViewModel>(), servicos.GetRequiredService<GitStation.App.Modulos.Personalizacao.IconesViewModel>(),
            cenario.Modelo, servicos.GetRequiredService<PainelDeProjetos>(), servicos.GetRequiredService<PainelDeGrupos>(),
            servicos.GetRequiredService<PainelTransferencia>());
        Mostrar(janela);
        janela.Receber(JanelaDeConfiguracoes.SecaoAtualizacoes);
        return janela;
    }

    static void Mostrar(Window janela)
    {
        if (PresentationSource.FromVisual(janela) is not null) return;
        (janela.Left, janela.Top, janela.ShowActivated, janela.WindowStartupLocation) = (-3000, 0, false, WindowStartupLocation.Manual);
        janela.Show();
    }

    static void Rodar(Func<Cenario, ServiceProvider, Task> corpo)
    {
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-atualizar-");
            var app = Application.Current;
            var principalAntes = app.MainWindow;
            // A principal nunca entra no fechamento: uma janela qualquer faz o papel dela.
            app.MainWindow = new Window();
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var gerente = new GerenteFalso();
                var servico = new ServicoDeInstalacoes(gerente, new("github:gitstation/teste", null), Path.Combine(dados.FullName, "atualizacao.json"), "0.2.38", false);
                var reinicio = new ReinicioQueConta(servicos.GetRequiredService<IReinicioDoApp>(), gerente);
                var modelo = new SobreViewModel(servico, ModoDeInicio.Ler([]), servicos.GetRequiredService<CoordenadorDeOperacoes>(), reinicio);
                await corpo(new Cenario(gerente, servico, modelo), servicos);
            }
            finally
            {
                foreach (var janela in app.Windows.OfType<Window>().Where(j => j != app.MainWindow).ToList()) janela.Close();
                app.MainWindow = principalAntes;
                dados.Delete(recursive: true);
            }
        });
    }

    sealed record Cenario(GerenteFalso Gerente, ServicoDeInstalacoes Servico, SobreViewModel Modelo);

    sealed class JanelaQueVeta(ContextoDeJanela contexto, bool vetar) : JanelaBase(contexto)
    {
        public bool Vetar { get; set; } = vetar;

        protected override bool PodeFechar() => !Vetar;
    }

    sealed class ReinicioQueConta(IReinicioDoApp real, GerenteFalso gerente) : IReinicioDoApp
    {
        public Task<string?> ReiniciarAsync() => real.ReiniciarAsync();

        public Task<string?> JanelaQueFicouAbertaAsync()
        {
            gerente.Fechamentos++;
            return real.JanelaQueFicouAbertaAsync();
        }
    }

    sealed class GerenteFalso : IFabricaDeGerente, IGerenteDeInstalacao
    {
        public string? Aplicada { get; private set; }

        public int Fechamentos { get; set; }

        public bool Instalado => true;

        public string VersaoAtual => "0.2.38";

        public IGerenteDeInstalacao Criar(string? origem, string? canal) => this;

        public Task<IReadOnlyList<LancamentoDaVersao>> ListarAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LancamentoDaVersao>>([new(Nova, null, 100), new("0.2.38", null, 100)]);

        public Task BaixarAsync(string versao, IProgress<int> progresso, CancellationToken ct = default) => Task.CompletedTask;

        public void AplicarEReiniciar(string versao) => Aplicada = versao;
    }
}
