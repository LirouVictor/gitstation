using GitStation.Core.Operacoes.ComDevelop;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Excluir;
using GitStation.Core.Operacoes.Renomear;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class BranchesTests : NucleoGitBase
{
    ExcluirEmLote Excluir(IRegrasDeProtecao? regras = null) =>
        new(Projetos, Dialogos, Progresso, new ExclusorDeRefs(GitExec, Consultas, regras ?? RegrasDeProtecao.Padrao), Consultas);

    RenomearBranchEmLote Renomear(IRegrasDeProtecao? regras = null) =>
        new(Projetos, Dialogos, Progresso, GitExec, Consultas, regras ?? RegrasDeProtecao.Padrao);

    ComDevelopEmLote ComDevelop() => new(Projetos, Dialogos, Progresso, GitExec, Consultas, Guarda, Resolvedor);

    static OpcoesDeExclusao Opcoes(string nome, bool remoto = false, bool backup = true, bool extra = false) =>
        new([nome], Local: true, Remoto: remoto, Backup: backup, ConfirmouExtra: extra);

    string[] Branches() => Repo.Rodar("branch", "--format=%(refname:short)").Split('\n');

    [Fact]
    public async Task Excluir_local_faz_backup_antes_de_apagar()
    {
        var sha = Repo.Rodar("rev-parse", "feature/exemplo");

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("feature/exemplo")));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Branches().Should().NotContain("feature/exemplo");
        var backup = Branches().Single(b => b.StartsWith("backup/feature-exemplo-", StringComparison.Ordinal));
        Repo.Rodar("rev-parse", backup).Should().Be(sha);
    }

    [Fact]
    public async Task Excluir_remoto_com_backup_e_sem_envio_deixa_o_backup_so_local()
    {
        var sha = Repo.Rodar("rev-parse", "feature/exemplo");

        var item = Unico(await Excluir(new RegrasDeProtecao([])).ExecutarAsync(Opcoes("feature/exemplo", remoto: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/exemplo").Should().BeEmpty();
        Repo.Rodar("ls-remote", "--heads", "origin", "backup/*").Should().BeEmpty("sem a opção, backup não vai ao origin");
        Repo.Rodar("rev-parse", Branches().Single(b => b.StartsWith("backup/feature-exemplo-", StringComparison.Ordinal))).Should().Be(sha);
    }

    [Fact]
    public async Task Excluir_so_no_origin_sem_envio_cria_o_backup_local_do_sha_remoto()
    {
        Repo.Rodar("checkout", "feature/exemplo");
        Repo.Commitar("so-no-origin.txt", "x\n", "só no origin");
        Repo.Rodar("push", "origin", "feature/exemplo");
        var remoto = Repo.Rodar("rev-parse", "feature/exemplo");
        Repo.Rodar("checkout", "main");
        Repo.Rodar("branch", "-D", "feature/exemplo");

        var item = Unico(await Excluir(new RegrasDeProtecao([])).ExecutarAsync(new OpcoesDeExclusao(["feature/exemplo"], Local: false, Remoto: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/exemplo", "backup/*").Should().BeEmpty();
        Repo.Rodar("rev-parse", Branches().Single(b => b.StartsWith("backup/feature-exemplo-", StringComparison.Ordinal))).Should().Be(remoto);
    }

    [Fact]
    public async Task Excluir_remoto_com_a_opcao_de_envio_manda_o_backup_ao_origin()
    {
        var item = Unico(await Excluir(new RegrasDeProtecao([])).ExecutarAsync(Opcoes("feature/exemplo", remoto: true) with { EnviarBackup = true }));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/exemplo").Should().BeEmpty();
        Repo.Rodar("ls-remote", "--heads", "origin", "backup/*").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Excluir_recusa_a_branch_que_mudou_durante_a_confirmacao()
    {
        var novo = Repo.Rodar("rev-parse", "main");
        Dialogos.AoConfirmar = _ => Repo.Rodar("branch", "-f", "feature/exemplo", novo);

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("feature/exemplo")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("mudou depois da prévia");
        Repo.Rodar("rev-parse", "feature/exemplo").Should().Be(novo);
        Branches().Should().NotContain(b => b.StartsWith("backup/feature-exemplo-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Excluir_recusa_trocar_a_branch_confirmada_por_uma_tag_homonima()
    {
        Dialogos.AoConfirmar = _ =>
        {
            Repo.Rodar("branch", "-D", "feature/exemplo");
            Repo.Rodar("tag", "feature/exemplo");
        };

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("feature/exemplo")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("mudou depois da prévia");
        Repo.Rodar("tag", "--list", "feature/exemplo").Should().Be("feature/exemplo");
    }

    [Fact]
    public async Task Excluir_preserva_branch_em_bisect_num_worktree_vinculado()
    {
        var pasta = Path.Combine(Repo.Raiz, "segundo-worktree");
        Repo.Rodar("worktree", "add", pasta, "feature/exemplo");
        Repo.Rodar("-C", pasta, "bisect", "start", "HEAD", "main");
        var antes = Repo.Rodar("rev-parse", "refs/heads/feature/exemplo");

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("feature/exemplo")));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("em uso");
        Repo.Rodar("rev-parse", "refs/heads/feature/exemplo").Should().Be(antes);
    }

    [Fact]
    public async Task Excluir_tag_anotada_usa_o_objeto_da_tag_no_lease_e_cria_backup()
    {
        Repo.Rodar("tag", "-a", "r1", "-m", "Marcação");
        Repo.Rodar("push", "origin", "refs/tags/r1");

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("r1", remoto: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("tag", "--list", "r1").Should().BeEmpty();
        Repo.Rodar("ls-remote", "--tags", "origin", "r1").Should().BeEmpty();
        Repo.Rodar("ls-remote", "--heads", "origin", "backup/tag-r1-*").Should().BeEmpty("sem a opção, o backup fica só local");
        Branches().Should().Contain(b => b.StartsWith("backup/tag-r1-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Branch_protegida_e_bloqueada_e_continua_la()
    {
        var item = Unico(await Excluir().ExecutarAsync(Opcoes("develop", extra: true)));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("BLOQUEADA");
        Branches().Should().Contain("develop");
    }

    [Fact]
    public async Task Branch_atual_nao_e_excluida_localmente()
    {
        Repo.Rodar("checkout", "feature/exemplo");

        var item = Unico(await Excluir(new RegrasDeProtecao([])).ExecutarAsync(Opcoes("feature/exemplo")));

        item.Mensagem.Should().Contain("branch atual");
        Branches().Should().Contain("feature/exemplo");
    }

    [Fact]
    public async Task Branch_sensivel_ou_sem_backup_exige_confirmacao_extra()
    {
        var sensivel = await Excluir().ExecutarAsync(Opcoes("develop"));
        var semBackup = await Excluir().ExecutarAsync(Opcoes("feature/exemplo", backup: false));

        sensivel.EhOk.Should().BeFalse();
        semBackup.EhOk.Should().BeFalse();
        Branches().Should().Contain(["develop", "feature/exemplo"]);
    }

    [Fact]
    public async Task Tag_e_excluida_quando_o_nome_nao_e_branch()
    {
        Repo.Rodar("tag", "v1.0");

        var item = Unico(await Excluir().ExecutarAsync(Opcoes("v1.0")));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("tag", "--list", "v1.0").Should().BeEmpty();
        Branches().Should().Contain(b => b.StartsWith("backup/tag-v1.0-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Renomear_publica_o_nome_novo_e_apaga_o_antigo_no_origin()
    {
        Repo.Rodar("checkout", "feature/exemplo");

        var item = Unico(await Renomear().ExecutarAsync(new OpcoesDeRenomear("feature/novo", PublicarNoOrigin: true)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.BranchAtual.Should().Be("feature/novo");
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/novo").Should().NotBeEmpty();
        Repo.Rodar("ls-remote", "--heads", "origin", "feature/exemplo").Should().BeEmpty();
    }

    [Fact]
    public async Task Renomear_para_nome_que_ja_existe_e_erro()
    {
        Repo.Rodar("checkout", "feature/exemplo");

        var item = Unico(await Renomear().ExecutarAsync(new OpcoesDeRenomear("develop")));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.BranchAtual.Should().Be("feature/exemplo");
    }

    [Fact]
    public async Task Com_develop_traz_a_develop_atualizada_do_origin_para_a_branch_atual()
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("dev.txt", "d\n", "develop novo");
        Repo.Rodar("push", "origin", "develop");
        Repo.Rodar("checkout", "feature/exemplo");

        var item = Unico(await ComDevelop().ExecutarAsync(new OpcoesDeComDevelop()));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        File.Exists(Arquivo("dev.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Com_develop_com_conflito_e_sem_decisao_aborta_e_deixa_o_repositorio_limpo()
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("c.txt", "da develop\n", "dev c");
        Repo.Rodar("push", "origin", "develop");
        Repo.Rodar("checkout", "feature/exemplo");
        Repo.Commitar("c.txt", "da feature\n", "feat c");

        var item = Unico(await ComDevelop().ExecutarAsync(new OpcoesDeComDevelop()));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
        File.ReadAllText(Arquivo("c.txt")).Should().Be("da feature\n");
    }
    [Fact]
    public async Task Merge_local_usa_a_branch_local_sem_atualiza_la_pelo_origin()
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("apenas-local.txt", "texto\n", "commit local");
        var origem = Repo.Rodar("rev-parse", "develop");
        Repo.Rodar("checkout", "feature/exemplo");

        var item = Unico(await ComDevelop().ExecutarAsync(new OpcoesDeComDevelop(AtualizarDoOrigin: false)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("merge-base", "HEAD", "develop").Should().Be(origem);
        Repo.Rodar("branch", "--show-current").Should().Be("feature/exemplo");
        File.Exists(Arquivo("apenas-local.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Revert_cria_um_novo_commit_e_preserva_o_historico()
    {
        Repo.Commitar("reverter.txt", "texto\n", "commit a reverter");
        var origem = Repo.Rodar("rev-parse", "HEAD");
        var revert = new GitStation.Core.Operacoes.Revert.RevertEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);

        var plano = await revert.PrepararAsync(Projetos.Marcados[0], origem);
        var item = Unico(await revert.ExecutarAsync(plano.Valor));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("rev-parse", "HEAD~1").Should().Be(origem);
        File.Exists(Arquivo("reverter.txt")).Should().BeFalse();
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
    }

    [Fact]
    public async Task Revert_com_conflito_preserva_o_estado_anterior()
    {
        Repo.Commitar("conflito-revert.txt", "primeira linha\n", "commit a reverter");
        var origem = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("conflito-revert.txt", "outra linha\n", "alteração posterior");
        var anterior = Repo.Rodar("rev-parse", "HEAD");
        var revert = new GitStation.Core.Operacoes.Revert.RevertEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);

        var plano = await revert.PrepararAsync(Projetos.Marcados[0], origem);
        var item = Unico(await revert.ExecutarAsync(plano.Valor));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(anterior);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Revert_de_merge_desfaz_somente_o_lado_oposto_ao_pai(int pai)
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("lado.txt", "lado\n", "Lado da branch develop");
        Repo.Rodar("checkout", "main");
        Repo.Commitar("base.txt", "base\n", "Lado da branch main");
        Repo.Rodar("merge", "--no-ff", "--no-edit", "develop");
        var revert = new GitStation.Core.Operacoes.Revert.RevertEmProjeto(Projetos, Dialogos, Progresso, GitExec, Consultas);
        var plano = (await revert.PrepararAsync(Projetos.Marcados[0], "HEAD")).Valor;
        plano.Pais.Should().HaveCount(2);
        (await revert.ExecutarAsync(plano)).EhOk.Should().BeFalse();
        var item = Unico(await revert.ExecutarAsync(plano with { Pai = pai }));
        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        File.Exists(Arquivo("base.txt")).Should().Be(pai == 1);
        File.Exists(Arquivo("lado.txt")).Should().Be(pai == 2);
    }
}
