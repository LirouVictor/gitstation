using GitStation.Core.Localizacao;
using GitStation.Core.Worktrees;

namespace GitStation.Tests.NucleoGit;

/// <summary>Worktrees nas operações em lote: fetch, checkout, criar e remover.</summary>
public sealed partial class WorktreesTests
{
    [Fact]
    public async Task Fetch_roda_uma_vez_por_repositorio_e_checkout_pula_a_branch_aberta_em_outra_worktree()
    {
        var pasta = NovaWorktree("feature/a", "a");
        var worktree = new Projeto("a", pasta) { WorktreeDe = Repo.Caminho };
        var projetos = new ProjetosEmMemoria([Projeto], [worktree]);
        projetos.Marcar(Projeto.Caminho, true);
        projetos.Marcar(pasta, true);

        new FetchEmLote(projetos, Dialogos, Progresso, GitExec).ProjetosAlvo(new()).Should().ContainSingle();

        var checkout = new GitStation.Core.Operacoes.Checkout.CheckoutEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas,
            new GitStation.Core.Operacoes.Checkout.AutoStash(GitExec, Consultas), avancado: Avancado);
        var item = Unico(await checkout.ExecutarAsync(new GitStation.Core.Operacoes.Checkout.OpcoesDeCheckout("feature/a")));
        item.Situacao.Should().Be(Situacao.Aviso);
        GitAvancado.MesmaPasta(item.Dados!.AbertaEm!.Caminho, pasta).Should().BeTrue(item.Dados.AbertaEm.Caminho);
        Repo.BranchAtual.Should().Be("main");
    }

    [Fact]
    public async Task Lote_usa_a_base_pedida_ou_a_padrao_e_abre_a_branch_que_ja_existe()
    {
        var lote = new NovaWorktreeEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas, Criacao);
        var mae = Path.Combine(Repo.Raiz, "conjunto");

        var semBase = await lote.PlanejarAsync(Projeto, new OpcoesDeWorktreeEmLote("hotfix/x", "release/9", mae));
        semBase.Aviso.Should().Contain("release/9");
        semBase.Plano.EhOk.Should().BeTrue(semBase.Plano.ToString());
        semBase.Pasta.Should().Be(Path.Combine(mae, "projeto-teste"));

        var existente = await lote.PlanejarAsync(Projeto, new OpcoesDeWorktreeEmLote("develop", "", mae));
        existente.Aviso.Should().Be(Mensagens.Formatar("WorktreeLoteBranchExiste", "develop"));
        existente.Plano.Valor.BranchLocal.Should().Be("develop");

        Unico(await lote.ExecutarAsync(new OpcoesDeWorktreeEmLote("hotfix/x", "develop", mae))).Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("rev-parse", "hotfix/x").Should().Be(Repo.Rodar("rev-parse", "develop"));
    }

    [Fact]
    public async Task Remover_em_lote_so_age_nas_worktrees_marcadas_com_a_previa_congelada()
    {
        var pasta = NovaWorktree("feature/a", "a");
        File.WriteAllText(Path.Combine(pasta, "novo.txt"), "x");
        var projetos = new ProjetosEmMemoria([Projeto], [new Projeto("a", pasta) { WorktreeDe = Repo.Caminho }]);
        projetos.Marcar(Projeto.Caminho, true);
        projetos.Marcar(pasta, true);
        var lote = new RemoverWorktreesEmLote(projetos, Dialogos, Progresso, Remocao);

        var item = Unico(await lote.ExecutarAsync(new OpcoesDeRemocaoEmLote()));
        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Dialogos.Previas.Should().ContainSingle().Which.Detalhes.Should().ContainSingle().Which.Should().Contain("1 não versionado");
        Directory.Exists(pasta).Should().BeFalse();
        Directory.Exists(Repo.Caminho).Should().BeTrue();
        Repo.Rodar("stash", "list", "--format=%gs").Should().Contain("worktree a");
    }
}
