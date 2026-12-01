using GitStation.App.Modulos.Configuracoes;
using GitStation.Core.Configuracoes;

namespace GitStation.App.Tests;

public sealed class DestinosDeCheckoutTests
{
    [Fact]
    public void Trocar_grupo_por_projeto_salva_apenas_o_projeto_e_reabrir_preserva_a_escolha()
    {
        var grupo = new DestinoDeCheckout("loja", "Grupo · Loja", false);
        var projeto = new DestinoDeCheckout(@"C:\projetos\loja", "Projeto · Loja", true);
        var modelo = new RegrasDeCheckoutViewModel();
        modelo.Carregar(RegraDeCheckout.Com(true, [new() { Origens = ["loja-web"], GrupoDestino = grupo.Id }]), [grupo, projeto]);
        modelo.Regras[0].Destino.Should().Be(grupo);

        modelo.Regras[0].Destino = projeto;
        var salvo = modelo.Montar();
        salvo.Validar().Should().BeNull();
        salvo.Todos[0].GrupoDestino.Should().BeEmpty();
        salvo.Todos[0].ProjetoDestino.Should().Be(projeto.Id);

        modelo.Carregar(salvo, [grupo, projeto]);
        modelo.Regras[0].Destino.Should().Be(projeto);
        modelo.AtualizarDestinos([grupo]);
        modelo.Regras[0].Destino!.Nome.Should().Contain("indisponível");
        modelo.Montar().Todos[0].ProjetoDestino.Should().Be(projeto.Id);
    }
}
