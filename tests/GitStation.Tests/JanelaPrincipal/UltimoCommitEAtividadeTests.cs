using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Saida;

namespace GitStation.Tests.JanelaPrincipal;

/// <summary>Último commit da opção Linhas detalhadas e a Atividade da sessão (lateral e faixa da Saída).</summary>
public sealed class UltimoCommitEAtividadeTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void Le_os_quatro_campos_do_formato_fixo()
    {
        var commit = UltimoCommit.Ler("a1b2c3d4\u001fAna Souza\u001f1767268800\u001fCorrige o frete: região \"sul\"\n");

        commit.Should().NotBeNull();
        commit!.Hash.Should().Be("a1b2c3d4");
        commit.Autor.Should().Be("Ana Souza");
        commit.Data.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1767268800));
        commit.Assunto.Should().Be("Corrige o frete: região \"sul\"");
    }

    [Fact]
    public void Assunto_com_separador_nao_perde_o_resto()
    {
        UltimoCommit.Ler("h\u001fa\u001f1\u001fum\u001fdois")!.Assunto.Should().Be("um\u001fdois");
        UltimoCommit.Ler("h\u001fa\u001f1\u001f")!.Assunto.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("fatal: your current branch 'main' does not have any commits yet")]
    [InlineData("h\u001fa\u001fnao-e-numero\u001fassunto")]
    [InlineData("\u001fa\u001f1\u001fassunto")]
    public void Saida_sem_os_campos_vira_nulo(string saida) => UltimoCommit.Ler(saida).Should().BeNull();

    [Fact]
    public async Task Leitor_traz_o_commit_do_head_e_ignora_pasta_que_nao_existe()
    {
        _repo.Commitar("frete.txt", "1", "Ajusta o cálculo do frete");
        var hash = _repo.Rodar("rev-parse", "HEAD");
        var ausente = new Projeto("sumiu", Path.Combine(_repo.Raiz, "nao-existe"));

        var lidos = await new LeitorDeUltimoCommit(GitDeTeste.Criar()).LerTodosAsync([_repo.ComoProjeto(), ausente]);

        lidos.Should().ContainKey(_repo.Caminho).And.NotContainKey(ausente.Caminho);
        var commit = lidos[_repo.Caminho];
        commit.Hash.Should().Be(hash);
        commit.Assunto.Should().Be("Ajusta o cálculo do frete");
        commit.Autor.Should().NotBeEmpty();
        commit.Data.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Repositorio_sem_commit_fica_de_fora()
    {
        var vazio = Path.Combine(_repo.Raiz, "vazio");
        Directory.CreateDirectory(vazio);
        var git = GitDeTeste.Criar();
        (await git.ExecutarBrutoAsync(Git.Em(vazio).Comando("init"))).Sucesso.Should().BeTrue();

        (await new LeitorDeUltimoCommit(git).LerAsync(vazio)).Should().BeNull();
    }

    static ResumoDoLote<int> Resumo(string operacao, params Situacao[] situacoes) => new(operacao,
        [.. situacoes.Select((s, i) => new ItemDoLote<int>(new Projeto($"p{i}", $@"C:\p{i}"),
            s switch { Situacao.Erro => ResultadoDoProjeto<int>.Falha("falhou"), Situacao.Aviso => ResultadoDoProjeto<int>.Aviso("aviso", 1), _ => ResultadoDoProjeto<int>.Ok(1) }))],
        false);

    [Fact]
    public void Atividade_guarda_a_mais_recente_primeiro_com_totais_e_titulo_da_saida()
    {
        var atividade = new AtividadeDaSessao();
        var avisos = 0;
        atividade.Mudou += () => avisos++;

        atividade.Registrar(Resumo("Fetch", Situacao.Ok, Situacao.Ok, Situacao.Aviso));
        var pull = Resumo("Pull", Situacao.Ok, Situacao.Erro);
        atividade.Registrar(pull);

        avisos.Should().Be(2);
        atividade.Recentes.Select(r => r.Operacao).Should().Equal("Pull", "Fetch");
        var fetch = atividade.Recentes[1];
        (fetch.Projetos, fetch.Oks, fetch.Avisos, fetch.Erros).Should().Be((3, 2, 1, 0));
        fetch.Situacao.Should().Be(SituacaoDaAtividade.Aviso);
        atividade.Ultimo!.Situacao.Should().Be(SituacaoDaAtividade.Erro);
        atividade.Ultimo.TituloNaSaida.Should().Be(FormatadorDeResumo.Linhas(pull, DateTime.Now)[0].Texto);
    }

    [Fact]
    public void Atividade_fica_so_com_as_ultimas()
    {
        var atividade = new AtividadeDaSessao();
        for (var i = 0; i < AtividadeDaSessao.Maximo + 5; i++) atividade.Registrar(Resumo($"Op {i}", Situacao.Ok));

        atividade.Recentes.Should().HaveCount(AtividadeDaSessao.Maximo);
        atividade.Ultimo!.Operacao.Should().Be($"Op {AtividadeDaSessao.Maximo + 4}");
    }

    [Fact]
    public async Task Atividade_ouve_o_resumo_que_vai_para_a_Saida()
    {
        var saida = new SaidaDeOperacoes();
        var dialogos = new DialogosComResumoNaSaida(new DialogosFalsos(), saida);
        using var atividade = new AtividadeDaSessao(dialogos);

        await dialogos.MostrarResumoAsync(Resumo("Push", Situacao.Ok));

        atividade.Ultimo!.Operacao.Should().Be("Push");
        saida.Linhas.Should().Contain(l => l.Texto == atividade.Ultimo.TituloNaSaida);
    }
}
