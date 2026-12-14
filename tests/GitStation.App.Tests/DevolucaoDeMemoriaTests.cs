using GitStation.App.Inicializacao;

namespace GitStation.App.Tests;

public sealed class DevolucaoDeMemoriaTests
{
    const long MiB = 1024 * 1024;

    [Fact]
    public void Coleta_depois_de_fechar_o_historico_grande()
    {
        // Medido com 27 mil commits: 54 a 84 MB no heap e 81 a 110 comprometidos, contra ~26 com o app parado.
        DevolucaoDeMemoria.Vale(alocado: 54 * MiB, comprometido: 81 * MiB, depoisDaUltima: 26 * MiB).Should().BeTrue();
    }

    [Fact]
    public void Nao_pausa_o_app_por_uma_janela_pequena()
    {
        DevolucaoDeMemoria.Vale(alocado: 30 * MiB, comprometido: 32 * MiB, depoisDaUltima: 26 * MiB).Should().BeFalse();
    }

    [Fact]
    public void Mede_a_sobra_a_partir_da_ultima_coleta()
    {
        // Heap vivo grande (outra janela pesada aberta) não basta: precisa ter crescido desde a última coleta.
        DevolucaoDeMemoria.Vale(alocado: 90 * MiB, comprometido: 100 * MiB, depoisDaUltima: 95 * MiB).Should().BeFalse();
        DevolucaoDeMemoria.Vale(alocado: 90 * MiB, comprometido: 120 * MiB, depoisDaUltima: 95 * MiB).Should().BeTrue();
    }
}
