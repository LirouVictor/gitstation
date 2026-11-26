using System.Windows;
using System.Windows.Interop;
using Menage.App.Controles;

namespace Menage.App.Tests;

public sealed class PosicaoDeJanelasTests
{
    [Fact]
    public void Janela_secundaria_usa_a_posicao_da_dona()
    {
        WpfDeTeste.Executar(() =>
        {
            var dona = new Window();
            var filha = new Window { WindowStartupLocation = WindowStartupLocation.CenterScreen };
            try
            {
                new WindowInteropHelper(dona).EnsureHandle();
                ServicoDeJanelas.CentralizarNaDona(filha, dona);

                filha.Owner.Should().BeSameAs(dona);
                filha.WindowStartupLocation.Should().Be(WindowStartupLocation.CenterOwner);
            }
            finally
            {
                filha.Close();
                dona.Close();
            }
        });
    }
}
