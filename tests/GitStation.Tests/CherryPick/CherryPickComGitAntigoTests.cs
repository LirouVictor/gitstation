using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.CherryPick;

/// <summary>Abaixo da versão mínima do Git, a fila e o lote recusam antes de tocar no repositório, na fila ou nos backups.</summary>
public sealed class CherryPickComGitAntigoTests : NucleoGitBase
{
    const string Antigo = "git version 2.44.1.windows.1";
    const string Atual = "git version 2.45.0.windows.1";

    readonly string _dados;
    readonly ServicoDaFila _servico;
    readonly GitComVersao _git;
    readonly ConsultasGit _consultas;

    public CherryPickComGitAntigoTests()
    {
        _dados = Path.Combine(Repo.Raiz, "dados");
        _servico = new(new Armazenamento<FilaDeCherryPick>(new PastaDeDados(_dados), CherryPickExtensions.ArquivoDaFila));
        _git = new GitComVersao(GitExec, Atual);
        _consultas = new ConsultasGit(_git);
    }

    [Theory]
    [InlineData("git version 2.44.1.windows.1", "2.44.1.windows.1")]
    [InlineData("git version 2.36.1", "2.36.1")]
    public async Task Fila_recusa_antes_de_mudar_qualquer_coisa(string versao, string instalada)
    {
        _servico.Adicionar(Commits(("a.txt", "a\n")));
        _servico.Configurar("develop", backup: true, atualizarDestino: true);
        _git.Linha = versao;
        var antes = Retrato();

        var resultado = await Fila().ExecutarAsync(new OpcoesDaFila());

        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Contain("2.45").And.Contain(instalada);
        SoLeuAVersao();
        Retrato().Should().Be(antes);
    }

    [Fact]
    public async Task Lote_recusa_antes_da_previa_e_do_checkout()
    {
        var plano = Plano();
        _git.Linha = Antigo;
        var antes = Retrato();

        var resultado = await Lote().ExecutarAsync(new OpcoesDeCherryPick([plano], "develop"));

        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Contain("2.45").And.Contain("2.44.1.windows.1");
        Dialogos.Previas.Should().BeEmpty();
        SoLeuAVersao();
        Retrato().Should().Be(antes);
    }

    [Theory]
    [InlineData("git version 2.45.0.windows.1")]
    [InlineData("git version 2.45.0")]
    [InlineData("git version 2.53.0.windows.1")]
    [InlineData("git version 3.0.0.windows.1")]
    [InlineData("desconhecida")]
    [InlineData(null)]
    public async Task Versao_suficiente_ilegivel_ou_ausente_nao_bloqueia(string? versao)
    {
        var item = Commits(("a.txt", "a\n"))[0];
        _servico.Adicionar([item]);
        _servico.Configurar("develop", backup: true, atualizarDestino: true);
        _git.Linha = versao;

        (await Fila().ExecutarAsync(new OpcoesDaFila())).EhOk.Should().BeTrue();
        item.Estado.Should().Be(EstadoDoItem.Aplicado, item.Detalhe);

        var lote = await Lote().ExecutarAsync(new OpcoesDeCherryPick([Plano()], "main"));
        Unico(lote).Dados!.Aplicados.Should().Be(1);
    }

    [Fact]
    public async Task Fila_parada_no_meio_continua_como_estava_ao_retomar()
    {
        _servico.Adicionar(Commits(("p.txt", "p\n"), ("q.txt", "q\n")));
        _servico.Configurar("develop", backup: true, atualizarDestino: true);
        var passos = 0;
        await Fila().ExecutarAsync(new OpcoesDaFila(() => passos++ > 0));
        Repo.Rodar("branch", "--list", "backup/*").Should().NotBeEmpty();
        _git.Linha = Antigo;
        _git.Comandos.Clear();
        var antes = Retrato();

        (await Fila().ExecutarAsync(new OpcoesDaFila())).EhOk.Should().BeFalse();

        SoLeuAVersao();
        Retrato().Should().Be(antes);

        _git.Linha = Atual;
        (await Fila().ExecutarAsync(new OpcoesDaFila())).EhOk.Should().BeTrue("depois de atualizar o Git a fila segue de onde parou");
        _servico.Fila.Estado.Should().Be(EstadoDaFila.Concluida);
    }

    [Fact]
    public async Task Recomecar_o_commit_em_conflito_e_recusado_sem_perder_a_resolucao()
    {
        await PausarEmConflitoAsync();
        Escrever("base.txt", "resolução em andamento\n");
        var antes = Retrato();

        (await Controle().TentarDeNovoAsync()).Should().Contain("2.45");

        Retrato().Should().Be(antes);
        File.ReadAllText(Arquivo("base.txt")).Should().Be("resolução em andamento\n");
    }

    [Fact]
    public async Task Continuar_e_abortar_o_que_esta_em_andamento_seguem_permitidos()
    {
        var itens = await PausarEmConflitoAsync();
        Escrever("base.txt", "resolvido\n");
        Repo.Rodar("add", "base.txt");

        (await Controle().RetomarAsync()).Resultado.Should().Be(Retomada.Pronto);
        itens[0].Estado.Should().Be(EstadoDoItem.Aplicado);

        await Controle().AbortarAsync(restaurar: true);
        _servico.Fila.Estado.Should().Be(EstadoDaFila.Abortada);
        itens[0].Estado.Should().Be(EstadoDoItem.Desfeito);
    }

    [Fact]
    public async Task Pular_o_commit_em_conflito_segue_permitido()
    {
        var itens = await PausarEmConflitoAsync();

        (await Controle().PularAsync()).Should().BeNull();

        itens.Select(i => i.Estado).Should().Equal(EstadoDoItem.Pulado, EstadoDoItem.Pendente);
        File.Exists(Arquivo(".git/CHERRY_PICK_HEAD")).Should().BeFalse();
    }

    [Fact]
    public async Task Ja_resolvi_sem_cherry_pick_em_andamento_nao_devolve_o_item_a_fila()
    {
        await PausarEmConflitoAsync();
        Repo.Rodar("cherry-pick", "--abort");
        var antes = Retrato();

        var (resultado, mensagem) = await Controle().RetomarAsync();

        resultado.Should().Be(Retomada.Erro);
        mensagem.Should().Contain("2.45");
        Retrato().Should().Be(antes);
    }

    /// <summary>Dois commits na fila, o primeiro em conflito na develop; dali em diante o Git é antigo.</summary>
    async Task<List<ItemDaFila>> PausarEmConflitoAsync()
    {
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("base.txt", "base\n", "base");
        Repo.Rodar("push", "origin", "develop");
        var itens = Commits(("base.txt", "da atividade\n"), ("b.txt", "b\n"));
        Repo.Rodar("checkout", "develop");
        Repo.Commitar("base.txt", "da develop\n", "muda na develop");
        Repo.Rodar("push", "origin", "develop");
        Repo.Rodar("checkout", "main");
        _servico.Adicionar(itens);
        _servico.Configurar("develop", backup: true, atualizarDestino: true);
        await Fila().ExecutarAsync(new OpcoesDaFila());
        itens[0].Estado.Should().Be(EstadoDoItem.Conflito, itens[0].Detalhe);
        _git.Linha = Antigo;
        return itens;
    }

    List<ItemDaFila> Commits(params (string Arquivo, string Conteudo)[] commits)
    {
        Repo.Rodar("checkout", "-b", "ativ", "develop");
        var itens = new List<ItemDaFila>();
        foreach (var (arquivo, conteudo) in commits)
        {
            Repo.Commitar(arquivo, conteudo, "VENDAS-1 " + arquivo);
            var hash = Repo.Rodar("rev-parse", "HEAD");
            itens.Add(new ItemDaFila { Projeto = Projeto.Nome, Caminho = Projeto.Caminho, Hash = hash, Curto = hash[..9], Assunto = arquivo });
        }

        Repo.Rodar("checkout", "main");
        return itens;
    }

    PlanoDeCherryPick Plano()
    {
        Repo.Rodar("checkout", "-b", "lote", "main");
        Repo.Commitar("lote.txt", "lote\n", "VENDAS-2 lote");
        var hash = Repo.Rodar("rev-parse", "HEAD");
        Repo.Rodar("checkout", "main");
        return new(Projeto, "destino", [new CommitResumido(hash, hash[..9], "", "Teste", "VENDAS-2 lote", "lote")]);
    }

    FilaDeCherryPickEmLote Fila() =>
        new(Projetos, Dialogos, Progresso, _servico, new PreparoDoProjeto(_git, _consultas), new AplicadorDaFila(_git, _consultas), new BackupsDaFila(_git));

    ControleDaFila Controle() => new(_servico, _git, _consultas, new BackupsDaFila(_git));

    CherryPickEmLote Lote() =>
        new(Projetos, Dialogos, Progresso, _git, _consultas, new AplicadorDeCommit(_git, _consultas, Resolvedor));

    void SoLeuAVersao() => _git.Comandos.Should().ContainSingle().Which.Argumentos.Should().Equal("--version");

    /// <summary>Refs (com backups), HEAD, operação em andamento, pasta e o arquivo da fila: o que a recusa não pode mudar.</summary>
    string Retrato() => string.Join('\n',
        Repo.Rodar("for-each-ref", "--format=%(refname) %(objectname)"), Repo.Rodar("symbolic-ref", "HEAD"), Repo.Rodar("status", "--porcelain=v2"),
        Repo.Rodar("reflog", "--format=%H %gs"), File.Exists(Arquivo(".git/CHERRY_PICK_HEAD")).ToString(), File.Exists(Arquivo(".git/FETCH_HEAD")).ToString(),
        string.Join('\n', Directory.Exists(_dados) ? Directory.GetFiles(_dados).Order(StringComparer.Ordinal).Select(File.ReadAllText) : []));
}
