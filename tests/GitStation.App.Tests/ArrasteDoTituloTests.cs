using System.Windows.Controls;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

/// <summary>Barra de título integrada: o que fica na faixa do topo e recebe clique não pode virar área de arrastar.</summary>
public class ArrasteDoTituloTests
{
    [Fact]
    public void Fundo_e_texto_soltos_arrastam_a_janela() => WpfDeTeste.Executar(() =>
    {
        var texto = new TextBlock { Text = "Projetos" };
        var painel = new Grid();
        painel.Children.Add(new Border { Child = texto });

        ArrasteDoTitulo.EhInterativo(texto).Should().BeFalse();
        ArrasteDoTitulo.EhInterativo(painel).Should().BeFalse();
        ArrasteDoTitulo.EhInterativo(null).Should().BeFalse();
    });

    [Fact]
    public void Botao_campo_e_lista_continuam_clicaveis_ate_pelo_texto_de_dentro() => WpfDeTeste.Executar(() =>
    {
        var rotulo = new TextBlock { Text = "Atualizar" };
        var botao = new Button { Content = rotulo };
        var painel = new StackPanel();
        painel.Children.Add(botao);

        ArrasteDoTitulo.EhInterativo(rotulo).Should().BeTrue();
        ArrasteDoTitulo.EhInterativo(new CampoDeBusca()).Should().BeTrue();
        ArrasteDoTitulo.EhInterativo(new ListBox()).Should().BeTrue();
    });

    [Fact]
    public void Item_clicavel_por_acesso_de_teclado_nao_arrasta() => WpfDeTeste.Executar(() =>
    {
        var icone = new TextBlock();
        var cartao = new Border { Child = icone };
        AcessoPorTeclado.SetAtivar(cartao, true);

        ArrasteDoTitulo.EhInterativo(icone).Should().BeTrue();
    });
}
