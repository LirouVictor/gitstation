using GitStation.App.Galeria;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.Core.Saida;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>Worktrees como sub-linhas: logo abaixo do principal, fora da contagem, recolhíveis e achadas pela busca.</summary>
public sealed class GradeComWorktreesTests : IDisposable
{
    readonly CoordenadorDeOperacoes _coordenador = new(new ExecutorDeOperacoes(), new SaidaDeOperacoes());

    public void Dispose() => _coordenador.Dispose();

    [Fact]
    public void Worktree_fica_sob_o_principal_recolhe_com_ele_e_aparece_na_busca_mesmo_recolhida()
    {
        var loja = new Projeto("loja", @"C:\exemplo\loja");
        var api = new Projeto("api", @"C:\exemplo\api");
        var hotfix = new Projeto("hotfix-frete", @"C:\exemplo\loja.worktrees\hotfix-frete") { WorktreeDe = loja.Caminho };
        var projetos = new ProjetosEmMemoria([loja, api], [hotfix]);
        using var grade = new GradeDeProjetosViewModel(projetos, new ConfiguracaoDeExemplo(), new LeitorDeExemplo(), _coordenador);

        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "hotfix-frete", "api");
        grade.Total.Should().Be(2, "worktree não conta como projeto");
        var principal = grade.Visiveis[0];
        principal.TemWorktrees.Should().BeTrue();
        principal.TextoDasWorktrees.Should().Be("1 worktree");
        grade.Visiveis[1].EhWorktree.Should().BeTrue();
        grade.Visiveis[1].EhWorktreeSolta.Should().BeFalse();

        grade.Visiveis[1].Marcado = true;
        projetos.Marcados.Should().ContainSingle().Which.Caminho.Should().Be(hotfix.Caminho);

        principal.WorktreesExpandidas = false;
        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "api");
        grade.Busca = "hotfix";
        grade.Visiveis.Select(i => i.Nome).Should().Equal("loja", "hotfix-frete");
        grade.Busca = "";
        grade.MostrarPasta(hotfix.Caminho).Should().NotBeNull();
        principal.WorktreesExpandidas.Should().BeTrue("ir para a worktree expande o principal");
        grade.Visiveis.Should().HaveCount(3);
    }
}
