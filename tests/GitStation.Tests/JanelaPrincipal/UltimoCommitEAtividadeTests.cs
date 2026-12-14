using GitStation.Core.Armazenamento;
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
    public void Historico_reabre_com_projetos_acoes_e_alvos_para_retentar()
    {
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repo.Raiz), "atividades", padrao: () => []);
        var projeto = _repo.ComoProjeto();
        var aviso = ResultadoDoProjeto<int>.Aviso("Sem remoto") with { Acao = AcaoDoResultado.ConfigurarRemoto };
        using (var primeira = new AtividadeDaSessao(arquivo: arquivo))
            primeira.Registrar(new ResumoDoLote<int>("Fetch", [new(projeto, aviso)], true)
            {
                LinhasNaoExecutadas = [new("pendente", Situacao.Aviso, "") { Caminho = _repo.Origin }],
                CaminhosParaRetomar = [_repo.Origin],
            });

        using var reaberta = new AtividadeDaSessao(arquivo: arquivo);
        reaberta.Recentes.Should().BeEmpty();
        var registro = reaberta.Historico.Should().ContainSingle().Subject;
        registro.Linhas.Should().ContainSingle().Which.Should().Be(
            new LinhaDoResumo(projeto.Nome, Situacao.Aviso, "Sem remoto") { Caminho = projeto.Caminho, Acao = AcaoDoResultado.ConfigurarRemoto });
        registro.NaoExecutadas.Should().ContainSingle().Which.Caminho.Should().Be(_repo.Origin);
        registro.CaminhosParaRetomar.Should().Equal(_repo.Origin);
    }

    static ResumoDoLote<int> ComRetomada(string operacao, string caminho) =>
        Resumo(operacao, Situacao.Erro) with { CaminhosParaRetomar = [caminho] };

    [Fact]
    public void Limpar_tira_as_concluidas_e_deixa_as_que_tem_o_que_retomar()
    {
        var atividade = new AtividadeDaSessao();
        atividade.Registrar(Resumo("Fetch", Situacao.Ok));
        atividade.Registrar(ComRetomada("Push", @"C:\p0"));
        atividade.Registrar(Resumo("Pull", Situacao.Ok, Situacao.Aviso));
        atividade.Registrar(Resumo("Rebase", Situacao.Erro));
        var avisos = 0;
        atividade.Mudou += () => avisos++;

        atividade.ContarParaLimpar().Should().Be((3, 1));
        atividade.Limpar().Should().Be(3);

        avisos.Should().Be(1);
        atividade.Historico.Should().ContainSingle().Which.Operacao.Should().Be("Push");
        atividade.Recentes.Should().ContainSingle().Which.CaminhosParaRetomar.Should().Equal(@"C:\p0");
        atividade.Ultimo!.Operacao.Should().Be("Push");
        atividade.ContarParaLimpar().Should().Be((0, 1));
    }

    [Fact]
    public void Limpar_sem_nada_removivel_nao_grava_nem_avisa()
    {
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repo.Raiz), "atividades", padrao: () => []);
        using var atividade = new AtividadeDaSessao(arquivo: arquivo);
        atividade.Registrar(ComRetomada("Push", @"C:\p0"));
        File.Delete(arquivo.Arquivo);
        var avisos = 0;
        atividade.Mudou += () => avisos++;

        atividade.Limpar().Should().Be(0);

        avisos.Should().Be(0);
        File.Exists(arquivo.Arquivo).Should().BeFalse();
        atividade.Historico.Should().ContainSingle();
    }

    [Fact]
    public void Limpar_vale_tambem_para_o_historico_salvo_ao_reabrir()
    {
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repo.Raiz), "atividades", padrao: () => []);
        using (var anterior = new AtividadeDaSessao(arquivo: arquivo))
        {
            anterior.Registrar(Resumo("Fetch", Situacao.Ok));
            anterior.Registrar(ComRetomada("Push", @"C:\p0"));
        }

        using (var atual = new AtividadeDaSessao(arquivo: arquivo))
        {
            atual.Registrar(Resumo("Pull", Situacao.Ok));
            atual.ContarParaLimpar().Should().Be((2, 1));
            atual.Limpar().Should().Be(2);
        }

        using var reaberta = new AtividadeDaSessao(arquivo: arquivo);
        reaberta.Historico.Should().ContainSingle().Which.Operacao.Should().Be("Push");
    }

    [Fact]
    public void Limpar_incluindo_as_para_retomar_esvazia_a_lista_e_o_arquivo()
    {
        var arquivo = new Armazenamento<RegistroDeAtividade[]>(new(_repo.Raiz), "atividades", padrao: () => []);
        using (var atividade = new AtividadeDaSessao(arquivo: arquivo))
        {
            atividade.Registrar(ComRetomada("Push", @"C:\p0"));
            atividade.Registrar(ComRetomada("Push", @"C:\p1"));
            atividade.Registrar(Resumo("Fetch", Situacao.Ok));
            atividade.ContarParaLimpar().Should().Be((1, 2));

            atividade.Limpar(incluirParaRetomar: true).Should().Be(3);

            atividade.Historico.Should().BeEmpty();
            atividade.Recentes.Should().BeEmpty();
            atividade.Ultimo.Should().BeNull();
        }

        using var reaberta = new AtividadeDaSessao(arquivo: arquivo);
        reaberta.Historico.Should().BeEmpty();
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

    [Fact]
    public async Task Log_arquivado_oculta_credenciais_tambem_em_linhas_fora_dos_detalhes_git()
    {
        var saida = new SaidaDeOperacoes();
        var dialogos = new DialogosComResumoNaSaida(new DialogosFalsos(), saida);
        using var atividade = new AtividadeDaSessao(dialogos);
        using (saida.IniciarEscopoGit())
        {
            saida.Escrever("Falha em https://usuario:senha@example.org/repo?token=segredo");
            await dialogos.MostrarResumoAsync(Resumo("Push", Situacao.Erro));
            saida.Escrever("Limpeza concluída depois do resumo");
        }

        var texto = string.Join("\n", atividade.Ultimo!.Log.Select(l => l.Texto));
        texto.Should().Contain("https://example.org/repo").And.Contain("Limpeza concluída depois do resumo")
            .And.NotContain("usuario:senha").And.NotContain("token=segredo");
    }
}
