using System.IO;
using GitStation.App.Modulos.Instalacoes;
using GitStation.Core.Atualizacao;

namespace GitStation.App.Tests;

public sealed class SobreHistoricoTests
{
    [Fact]
    public void Sobre_descreve_as_instalacoes_anteriores_em_termos_neutros()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-sobre-");
        try
        {
            var servico = new ServicoDeInstalacoes(new OrigemDeTeste(), new(null, null), pasta.FullName, "0.2.20");
            var detector = new DetectorDoAppAntigo(pasta.FullName);
            new SobreViewModel(servico, detector).Antigo.Should().Be("Nenhuma instalação anterior encontrada.");

            pasta.CreateSubdirectory("GM_Anterior");
            new SobreViewModel(servico, detector).Antigo.Should().StartWith("Instalações anteriores encontradas: 1.");
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public async Task Historico_offline_preserva_selecao_e_acrescenta_as_notas_de_uma_versao_nova()
    {
        var gerente = new OrigemDeTeste();
        var servico = new ServicoDeInstalacoes(gerente, new("github:gitstation/teste", null), Path.GetTempPath(), "0.2.20");
        var modelo = new SobreViewModel(servico, new DetectorDoAppAntigo(), ModoDeInicio.Ler([]));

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

        public IGerenteDeInstalacao Criar(string? origem, string? canal) => this;

        public Task<IReadOnlyList<LancamentoDaVersao>> ListarAsync(CancellationToken ct = default) => Offline
            ? Task.FromException<IReadOnlyList<LancamentoDaVersao>>(new IOException("Sem conexão."))
            : Task.FromResult<IReadOnlyList<LancamentoDaVersao>>([new(VersaoNaOrigem, $"## {VersaoNaOrigem} - 2026-12-02\n### Adicionado\n- Nova visualização.", 100)]);

        static string VersaoDepoisDoChangelog()
        {
            var ultima = HistoricoDeVersoes.Incorporado.Max(v => Version.Parse(v.Versao))!;
            return new Version(ultima.Major, ultima.Minor, ultima.Build + 1).ToString();
        }

        public Task BaixarAsync(string versao, IProgress<int> progresso, CancellationToken ct = default) => throw new NotSupportedException();

        public void AplicarEReiniciar(string versao) => throw new NotSupportedException();
    }
}
