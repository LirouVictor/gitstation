using GitStation.Core.Estado;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Repos;
using GitStation.TestKit;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class PushComPreviaTests : NucleoGitBase
{
    PushEmLote Push()
    {
        var regras = new RegrasDeProtecao([]);
        return new(Projetos, Dialogos, Progresso, new LeitorDeEstado(GitExec), regras, new(GitExec, regras));
    }

    [Fact]
    public async Task Push_envia_ao_origin_confirmado_mesmo_com_outro_destino_padrao()
    {
        using var outro = RepositorioDescartavel.Criar();
        Repo.Rodar("remote", "add", "backup", outro.Origin);
        Repo.Rodar("config", "remote.pushDefault", "backup");
        Repo.Commitar("novo.txt", "conteúdo\n", "commit local");
        var head = Repo.Rodar("rev-parse", "HEAD");
        var backupAntes = Repo.Rodar("ls-remote", "backup", "refs/heads/main");
        var push = Push();
        var previa = await push.ListarAsync([Projeto]);
        previa.Should().ContainSingle().Which.Destino.Should().StartWith("origin/main");

        var item = Unico(await push.ExecutarAsync(new OpcoesDePush(Previa: previa)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", "origin", "refs/heads/main").Should().StartWith(head);
        Repo.Rodar("ls-remote", "backup", "refs/heads/main").Should().Be(backupAntes);
    }

    [Fact]
    public async Task Push_usa_a_url_de_envio_configurada_e_define_upstream_da_branch_nova()
    {
        var destino = Path.Combine(Repo.Raiz, "destino.git");
        Repo.Rodar("init", "--bare", "-b", "main", destino);
        Repo.Rodar("remote", "set-url", "--push", "origin", destino);
        Repo.Rodar("switch", "-c", "feat/novo");
        var push = Push();
        var previa = await push.ListarAsync([Projeto]);

        var item = Unico(await push.ExecutarAsync(new OpcoesDePush(PublicarNova: true, Previa: previa)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", destino, "refs/heads/feat/novo").Should().StartWith(Repo.Rodar("rev-parse", "HEAD"));
        Repo.Rodar("ls-remote", "origin", "refs/heads/feat/novo").Should().BeEmpty();
        Repo.Rodar("rev-parse", "--abbrev-ref", "feat/novo@{upstream}").Should().Be("origin/feat/novo");
    }

    [Fact]
    public async Task Push_funciona_com_o_separador_e_a_trava_em_git_legado_e_atual()
    {
        Repo.Commitar("local.txt", "alteração\n", "commit local");
        var head = Repo.Rodar("rev-parse", "HEAD");
        var ponta = Repo.Rodar("rev-parse", "origin/main");
        var args = Git.Em(Repo.Caminho).Config("remote.origin.pushurl", "").Config("remote.origin.pushurl", Repo.Origin);
        var urls = await GitExec.ExecutarBrutoAsync(args.Comando("remote").Argumento("get-url").Opcao("--push").Opcao("--all").Caminhos(["origin"]));
        if (urls.Texto.StartsWith('\n') || urls.Texto.StartsWith('\r'))
        {
            var formatoAntigo = await GitExec.ExecutarBrutoAsync(args.Comando("push").Opcao("--dry-run")
                .Opcao($"--force-with-lease=refs/heads/main:{ponta}").Caminhos(["origin", $"{head}:refs/heads/main"]));
            formatoAntigo.CodigoDeSaida.Should().Be(128);
            formatoAntigo.TextoErro.Should().Contain("no path specified");
        }

        var item = Unico(await Push().ExecutarAsync(new OpcoesDePush()));
        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", "origin", "refs/heads/main").Should().StartWith(head);
        Repo.Rodar("remote").Should().Be("origin");
    }

    [Fact]
    public async Task Destino_temporario_entrega_nome_e_url_ao_pre_push_sem_gravar_remote()
    {
        var hook = Path.Combine(Repo.Caminho, ".git", "hooks", "pre-push");
        File.WriteAllText(hook, "#!/bin/sh\nprintf '%s\\n' \"$1\" \"$2\" > argumentos-pre-push.txt\n");
        var head = Repo.Rodar("rev-parse", "HEAD");
        var git = new GitSemResetDePushUrl(GitExec, Repo.Origin);

        var destino = await DestinoRemoto.ComandoPushAsync(git, Repo.Caminho, "origin", Repo.Origin, CancellationToken.None);
        destino.EhOk.Should().BeTrue(destino.ToString());
        var (args, nome) = destino.Valor;
        var push = await git.ExecutarAsync(args.Caminhos([nome, $"{head}:refs/heads/feat/hook"]));

        push.EhOk.Should().BeTrue(push.ToString());
        nome.Should().StartWith("gitstation-");
        File.ReadAllLines(Path.Combine(Repo.Caminho, "argumentos-pre-push.txt")).Should().Equal(nome, Repo.Origin);
        Repo.Rodar("remote").Should().Be("origin");
    }

    sealed class GitSemResetDePushUrl(IGit git, string url) : IGit
    {
        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) =>
            git.ExecutarAsync(args, cancelar);

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            args.Argumentos.Contains("remote.origin.pushurl=") && args.Argumentos.Contains("get-url")
                ? Task.FromResult(RunnerFalso.Saida(0, $"\n{url}\n"))
                : git.ExecutarBrutoAsync(args, cancelar);
    }

    [Fact]
    public async Task Push_forcado_preserva_a_ponta_remota_que_mudou_durante_a_confirmacao()
    {
        Repo.Commitar("novo.txt", "conteúdo\n", "commit local");
        var antes = Repo.Rodar("ls-remote", "origin", "refs/heads/main");
        Dialogos.AoConfirmar = _ =>
        {
            Repo.AvancarOrigin();
            Repo.Rodar("fetch", "origin");
        };

        var item = Unico(await Push().ExecutarAsync(new OpcoesDePush(Forcar: true)));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("mudou depois da prévia");
        var remoto = Repo.Rodar("ls-remote", "origin", "refs/heads/main");
        remoto.Should().NotBe(antes).And.NotStartWith(Repo.Rodar("rev-parse", "HEAD"));
        remoto.Should().StartWith(Repo.Rodar("rev-parse", "refs/remotes/origin/main"));
    }

    [Fact]
    public async Task Push_recusa_enviar_quando_head_local_mudou_depois_da_previa()
    {
        Repo.Commitar("primeiro.txt", "1\n", "primeiro");
        var push = Push();
        var previa = await push.ListarAsync([Projeto]);
        var remoto = Repo.Rodar("ls-remote", "origin", "refs/heads/main");
        Repo.Commitar("segundo.txt", "2\n", "segundo");

        var item = Unico(await push.ExecutarAsync(new OpcoesDePush(Previa: previa)));

        item.Situacao.Should().Be(Situacao.Erro);
        item.Mensagem.Should().Contain("commit local ou o destino mudou");
        Repo.Rodar("ls-remote", "origin", "refs/heads/main").Should().Be(remoto);
    }
}
