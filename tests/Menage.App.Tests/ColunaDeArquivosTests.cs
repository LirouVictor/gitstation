using System.Windows.Controls;
using Menage.App.Modulos.Diff;

namespace Menage.App.Tests;

public sealed class ColunaDeArquivosTests
{
    [Fact]
    public void Recolher_e_expandir_reserva_a_largura_correta()
    {
        WpfDeTeste.Executar(() =>
        {
            var coluna = new ColumnDefinition();
            var painel = new AnimadorLista(coluna, 54, 330);
            var estados = new List<bool>();
            painel.Terminou += estados.Add;

            painel.Alternar();
            coluna.Width.Value.Should().Be(54);
            painel.Alternar();
            coluna.Width.Value.Should().Be(330);
            estados.Should().Equal(false, true);
        });
    }
}
