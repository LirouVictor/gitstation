using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Projetos;

namespace GitStation.App.Tests;

public sealed class ListaDeStashTests
{
    [Fact]
    public void Ordena_por_instante_entre_projetos_e_preserva_marcacoes_ao_filtrar()
    {
        var core = new Projeto("Core", @"C:\core");
        var outro = new Projeto("Web", @"C:\web");
        var antigo = new LinhaDeStashPop(new(core, "stash@{1}", "abc123", "", "Refatoração") { InstanteUnix = 100 }) { Marcado = true };
        var recente = new LinhaDeStashPop(new(core, "stash@{0}", "abc456", "", "On feature/menu: menu") { InstanteUnix = 200 });
        var intermedio = new LinhaDeStashPop(new(outro, "stash@{0}", "def123", "", "Layout") { InstanteUnix = 150 });
        var linhas = new[] { intermedio, antigo, recente };

        JanelaDeStashPop.FiltrarEOrdenar(linhas, "", false).Should().Equal(recente, intermedio, antigo);
        JanelaDeStashPop.FiltrarEOrdenar(linhas, "", true).Should().Equal(antigo, intermedio, recente);
        JanelaDeStashPop.FiltrarEOrdenar(linhas, " REFATORACAO ", false).Should().Equal(antigo);
        JanelaDeStashPop.FiltrarEOrdenar(linhas, "web", false).Should().Equal(intermedio);
        JanelaDeStashPop.FiltrarEOrdenar(linhas, "ABC456", false).Should().Equal(recente);
        JanelaDeStashPop.FiltrarEOrdenar(linhas, "feature/menu", false).Should().Equal(recente);
        antigo.Marcado.Should().BeTrue();
    }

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
