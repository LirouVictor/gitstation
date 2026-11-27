using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Projetos;

namespace GitStation.App.Tests;

public sealed class ListaDeStashTests
{
    [Fact]
    public void Atualizar_preserva_marcacao_por_projeto_e_hash_mesmo_com_posicao_diferente()
    {
        var projeto = new Projeto("core", @"C:\core");
        var stash = new EntradaDeStash(projeto, "stash@{0}", "hash-a", "", "Alterações A");
        var novas = JanelaDeStashPop.AtualizarLinhas([new(stash) { Marcado = true }],
        [
            new(projeto, "stash@{0}", "hash-b", "", "Alterações B"),
            stash with { Ref = "stash@{1}" },
            stash with { Projeto = new Projeto("web", @"C:\web") },
        ]);
        novas.Where(l => l.Marcado).Should().ContainSingle().Which.Entrada.Ref.Should().Be("stash@{1}");
    }
}
