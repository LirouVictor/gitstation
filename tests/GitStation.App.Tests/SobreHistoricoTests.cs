using System.IO;
using System.Windows.Threading;
using GitStation.App.Modulos.Instalacoes;
using GitStation.Core.Atualizacao;

namespace GitStation.App.Tests;

public sealed class SobreHistoricoTests
{
    [Fact]
    public void Consulta_automatica_respeita_a_preferencia_e_a_consulta_manual_continua_disponivel()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var pasta = Directory.CreateTempSubdirectory("gitstation-consulta-");
            try
            {
                var caminho = Path.Combine(pasta.FullName, "atualizacao.json");
                var origem = new OrigemDeTeste { Offline = false };
                var servico = new ServicoDeInstalacoes(origem, new("github:gitstation/teste", null), caminho, "0.2.20", false);
                var avisos = new List<string>();
                using var automatica = new VerificacaoAutomatica(servico, Dispatcher.CurrentDispatcher, avisos.Add);
                var modelo = new SobreViewModel(servico, ModoDeInicio.Ler([]));

                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                avisos.Should().BeEmpty();
                await modelo.VerificarAsync();
                modelo.PodeAtualizar.Should().BeTrue();
                avisos.Should().BeEmpty();

                modelo.VerificarAutomaticamente = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                avisos.Should().Equal(origem.VersaoNaOrigem);
                OpcoesDeAtualizacao.Carregar(caminho, usarOrigemDoAmbiente: false).VerificarAutomaticamente.Should().BeTrue();

                modelo.VerificarAutomaticamente = false;
                origem.ConsultaPendente = new();
                modelo.VerificarAutomaticamente = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var cancelamento = origem.CancelamentoDaUltimaConsulta;
                cancelamento.CanBeCanceled.Should().BeTrue();

                modelo.VerificarAutomaticamente = false;
                cancelamento.IsCancellationRequested.Should().BeTrue();
                origem.ConsultaPendente.SetResult([new(origem.VersaoNaOrigem, null, 100)]);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                avisos.Should().Equal(origem.VersaoNaOrigem);
                OpcoesDeAtualizacao.Carregar(caminho, usarOrigemDoAmbiente: false).VerificarAutomaticamente.Should().BeFalse();
            }
            finally { pasta.Delete(recursive: true); }
        });
    }

    [Fact]
    public async Task Historico_offline_preserva_selecao_e_acrescenta_as_notas_de_uma_versao_nova()
    {
        var gerente = new OrigemDeTeste();
        var servico = new ServicoDeInstalacoes(gerente, new("github:gitstation/teste", null), Path.GetTempPath(), "0.2.20");
        var modelo = new SobreViewModel(servico, ModoDeInicio.Ler([]));

        modelo.SelecionadaNoHistorico!.Entrada.Versao.Should().Be("0.2.20");
        modelo.SelecionadaNoHistorico.EhAtual.Should().BeTrue();
        modelo.SelecionadaNoHistorico = modelo.Historico.Single(v => v.Entrada.Versao == "0.2.18");

        await modelo.VerificarAsync();

        modelo.Status.Should().Be("Não foi possível verificar.");
        modelo.SelecionadaNoHistorico!.Entrada.Versao.Should().Be("0.2.18");
        modelo.SelecionadaNoHistorico.SemNotas.Should().BeFalse();

        gerente.Offline = false;
        await modelo.VerificarAsync();

        modelo.PodeAtualizar.Should().BeTrue();
        modelo.PodeVoltar.Should().BeFalse();
        modelo.SelecionadaNoHistorico!.Entrada.Versao.Should().Be("0.2.18");
        var nova = modelo.Historico[0];
        nova.Entrada.Versao.Should().Be(gerente.VersaoNaOrigem);
        nova.EhMaisNova.Should().BeTrue();
        nova.Entrada.Secoes.Should().ContainSingle().Which.Itens.Should().Equal("Nova visualização.");
    }

    sealed class OrigemDeTeste : IFabricaDeGerente, IGerenteDeInstalacao
    {
        public bool Offline { get; set; } = true;

        public bool Instalado => true;

        public string VersaoAtual => "0.2.20";

        public string VersaoNaOrigem { get; } = VersaoDepoisDoChangelog();

        public TaskCompletionSource<IReadOnlyList<LancamentoDaVersao>>? ConsultaPendente { get; set; }

        public CancellationToken CancelamentoDaUltimaConsulta { get; private set; }

        public IGerenteDeInstalacao Criar(string? origem, string? canal) => this;

        public Task<IReadOnlyList<LancamentoDaVersao>> ListarAsync(CancellationToken ct = default)
        {
            CancelamentoDaUltimaConsulta = ct;
            if (ConsultaPendente is { } consulta) return consulta.Task;
            return Offline
                ? Task.FromException<IReadOnlyList<LancamentoDaVersao>>(new IOException("Sem conexão."))
                : Task.FromResult<IReadOnlyList<LancamentoDaVersao>>([new(VersaoNaOrigem, $"## {VersaoNaOrigem} - 2026-12-02\n### Adicionado\n- Nova visualização.", 100)]);
        }

        static string VersaoDepoisDoChangelog()
        {
            var ultima = HistoricoDeVersoes.Incorporado.Max(v => Version.Parse(v.Versao))!;
            return new Version(ultima.Major, ultima.Minor, ultima.Build + 1).ToString();
        }

        public Task BaixarAsync(string versao, IProgress<int> progresso, CancellationToken ct = default) => throw new NotSupportedException();

        public void AplicarEReiniciar(string versao) => throw new NotSupportedException();
    }
}
