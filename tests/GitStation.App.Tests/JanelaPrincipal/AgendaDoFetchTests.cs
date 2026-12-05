using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Configuracoes;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class AgendaDoFetchTests : IDisposable
{
    sealed class RelogioManual : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    readonly RelogioManual _relogio = new();
    readonly AgendaDoFetch _agenda;

    public AgendaDoFetchTests() => _agenda = new AgendaDoFetch(_relogio, () => { });

    public void Dispose() => _agenda.Dispose();

    [Fact]
    public void Intervalo_vem_das_configuracoes_com_o_padrao_de_10_minutos()
    {
        AgendaDoFetch.IntervaloDe(new ConfiguracoesGerais()).Should().Be(TimeSpan.FromMinutes(10));
        AgendaDoFetch.IntervaloDe(new ConfiguracoesGerais { Git = new ConfigDeGit { FetchMinutos = 1 } }).Should().Be(TimeSpan.FromMinutes(1));
        _agenda.Intervalo.Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Mudar_o_intervalo_reagenda_a_partir_do_momento_da_mudanca()
    {
        _agenda.Configurar(true, TimeSpan.FromMinutes(10));
        _agenda.Proximo.Should().Be(_relogio.Agora.AddMinutes(10));

        _relogio.Agora = _relogio.Agora.AddMinutes(7);
        _agenda.Configurar(true, TimeSpan.FromMinutes(1));

        _agenda.Intervalo.Should().Be(TimeSpan.FromMinutes(1));
        _agenda.Proximo.Should().Be(_relogio.Agora.AddMinutes(1));
        ContagemDoFetch.Calcular(true, false, _agenda.Proximo, _relogio.Agora.AddSeconds(30), _agenda.Intervalo).Fracao.Should().BeApproximately(0.5, 0.001);
    }

    [Fact]
    public void Disparo_avanca_um_intervalo_e_desligado_nao_tem_proximo()
    {
        _agenda.Configurar(true, TimeSpan.FromMinutes(3));
        _relogio.Agora = _relogio.Agora.AddMinutes(3);
        _agenda.Avancar();
        _agenda.Proximo.Should().Be(_relogio.Agora.AddMinutes(3));

        _agenda.Configurar(false, TimeSpan.FromMinutes(3));
        _agenda.Proximo.Should().BeNull();
        _agenda.Avancar();
        _agenda.Proximo.Should().BeNull();
    }
}
