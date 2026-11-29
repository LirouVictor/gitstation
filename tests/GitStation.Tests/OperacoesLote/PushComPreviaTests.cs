using GitStation.Core.Estado;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;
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

        var item = Unico(await push.ExecutarAsync(new OpcoesDePush(Previa: previa)));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("ls-remote", destino, "refs/heads/feat/novo").Should().StartWith(Repo.Rodar("rev-parse", "HEAD"));
        Repo.Rodar("ls-remote", "origin", "refs/heads/feat/novo").Should().BeEmpty();
        Repo.Rodar("rev-parse", "--abbrev-ref", "feat/novo@{upstream}").Should().Be("origin/feat/novo");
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
