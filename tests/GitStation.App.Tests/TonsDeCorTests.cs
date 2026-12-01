using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Tema;

namespace GitStation.App.Tests;

public class TonsDeCorTests
{
    [Fact]
    public void Todo_tom_aponta_para_um_pincel_que_todo_tema_tem() => WpfDeTeste.Executar(() =>
    {
        foreach (var tema in new CatalogoDeTemas().Todos)
        {
            var recursos = DicionarioDoTema.Montar(tema);
            foreach (var tom in Enum.GetValues<TomDeCor>())
                recursos.Contains(TonsDeCor.Chave(tom)).Should().BeTrue($"{tom} precisa existir no tema {tema.Id}");
        }
    });

    [Fact]
    public void Roxo_e_o_roxo_do_logo() => TonsDeCor.Chave(TomDeCor.Roxo).Should().Be("Tema.MarcaRoxo");

    [Theory]
    [InlineData("Fetch", TomDeCor.Azul)]
    [InlineData("Pull", TomDeCor.Azul)]
    [InlineData("Pull com stash", TomDeCor.Azul)]
    [InlineData("Commit", TomDeCor.Verde)]
    [InlineData("Push", TomDeCor.Destaque)]
    [InlineData("Checkout", TomDeCor.Roxo)]
    [InlineData("Cherry-pick", TomDeCor.Roxo)]
    [InlineData("Branch", TomDeCor.Roxo)]
    [InlineData("Stash", TomDeCor.Amarelo)]
    public void Icones_da_barra_de_acoes_tem_cor_por_tipo(string pilula, TomDeCor tom) =>
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == pilula).Tom.Should().Be(tom);
}
