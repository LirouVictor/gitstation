using System.Collections.Concurrent;
using System.Text;

namespace GitStation.Tests.Diff;

/// <summary>Trocar de arquivo no editor de conflito: uma leitura só, poucos processos de git e os lados guardados por operação.</summary>
public sealed class AberturaDoConflitoTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly GitContado _git = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    sealed class GitContado(IGit git) : IGit
    {
        int _emCurso;

        public ConcurrentQueue<string> Comandos { get; } = new();

        /// <summary>Rodadas em série: um comando que começa sem nenhum outro em curso abre uma rodada nova.</summary>
        public int Rodadas { get; private set; }

        public void Zerar()
        {
            Comandos.Clear();
            Rodadas = 0;
        }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) => Contar(args, () => git.ExecutarBrutoAsync(args, cancelar));

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) => Contar(args, () => git.ExecutarAsync(args, cancelar));

        async Task<T> Contar<T>(GitArgs args, Func<Task<T>> executar)
        {
            Comandos.Enqueue(args.ToString());
            if (Interlocked.Increment(ref _emCurso) == 1) Rodadas++;
            try { return await executar(); }
            finally { Interlocked.Decrement(ref _emCurso); }
        }
    }

    void MergeComConflitos()
    {
        _repo.Commitar("a.txt", "a\nb\nc\n", "base a");
        _repo.Commitar("b.txt", "a\nb\nc\n", "base b");
        _repo.Rodar("checkout", "-b", "outra");
        _repo.Commitar("a.txt", "a\nB OUTRA\nc\n", "outra a");
        _repo.Commitar("b.txt", "a\nB OUTRA\nc\n", "outra b");
        _repo.Rodar("rm", "-q", "--", "README.md");
        _repo.Rodar("commit", "-m", "outra apaga");
        _repo.Rodar("checkout", "main");
        _repo.Commitar("a.txt", "a\nB MAIN\nc\n", "main a");
        _repo.Commitar("b.txt", "a\nB MAIN\nc\n", "main b");
        _repo.Commitar("README.md", "mudou na main\n", "main muda readme");
        var merge = () => _repo.Rodar("merge", "outra");
        merge.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Trocar_de_arquivo_usa_seis_processos_de_git_em_duas_rodadas_e_le_os_lados_uma_vez()
    {
        MergeComConflitos();
        var servico = new ServicoConflito(_git);
        var lista = (await servico.ListarAsync(_repo.Caminho)).Valor;
        var a = lista.Single(x => x.Caminho == "a.txt");
        var b = lista.Single(x => x.Caminho == "b.txt");

        _git.Zerar();
        var primeiro = await servico.AbrirAsync(_repo.Caminho, a);
        var (noPrimeiro, rodadasNoPrimeiro) = (_git.Comandos.Count, _git.Rodadas);
        _git.Zerar();
        var segundo = await servico.AbrirAsync(_repo.Caminho, b);

        primeiro.Valor.Should().BeOfType<AberturaDoConflito.Texto>().Which.Arquivo.Atual.Should().Equal("a", "B MAIN", "c");
        var texto = segundo.Valor.Should().BeOfType<AberturaDoConflito.Texto>().Which.Arquivo;
        texto.Entrando.Should().Equal("a", "B OUTRA", "c");
        texto.Origem.Should().Equal("a", "b", "c");
        texto.Lados.TituloEntrando.Should().Be("outra");
        // Antes eram 20 em série (prévia + carga, cada uma com estado, estágios, lados e revalidação).
        _git.Comandos.Should().HaveCountLessThanOrEqualTo(6, "estado (2) + estágios num cat-file + check-attr + revalidação (2); os lados já foram lidos")
            .And.ContainSingle(c => c.Contains("cat-file --batch", StringComparison.Ordinal))
            .And.NotContain(c => c.Contains("--abbrev-ref", StringComparison.Ordinal) || c.Contains(" show ", StringComparison.Ordinal) || c.Contains("merge-file", StringComparison.Ordinal));
        _git.Rodadas.Should().Be(2, "estado com estágios e, depois, atributos com revalidação");
        noPrimeiro.Should().BeLessThanOrEqualTo(9, "na primeira troca entram os 3 comandos dos lados");
        rodadasNoPrimeiro.Should().BeLessThanOrEqualTo(3, "os lados correm junto com o estado; só o log do commit espera a pasta do git");
    }

    [Fact]
    public async Task Backport_compara_o_commit_com_a_base_e_preserva_o_arquivo_de_trabalho()
    {
        const string caminho = "Messages_es_ES.java";
        _repo.Commitar(caminho, "topo\nPRODUTO_RESTRITO_NAO_ENVIADO\nfim\n", "versao antiga");
        _repo.Rodar("checkout", "-b", "nova");
        _repo.Commitar(caminho, "topo\nMSG_DE_OUTRA_ATIVIDADE\nPRODUTO_RESTRITO_NAO_ENVIADO\nfim\n", "outra atividade");
        _repo.Commitar(caminho, "topo\nMSG_DE_OUTRA_ATIVIDADE\nPEDIDO_MSG_NOVA\nfim\n", "correcao");
        _repo.Rodar("checkout", "main");
        _repo.Commitar(caminho, "topo\nTEXTO_LOCAL\nfim\n", "versao de destino");
        var cherryPick = () => _repo.Rodar("cherry-pick", "nova");
        cherryPick.Should().Throw<InvalidOperationException>();
        var arquivo = Path.Combine(_repo.Caminho, caminho);
        var antes = File.ReadAllBytes(arquivo);
        var servico = new ServicoConflito(_git);
        var conflito = (await servico.ListarAsync(_repo.Caminho)).Valor.Single();

        var abertura = await servico.AbrirAsync(_repo.Caminho, conflito);
        var carregado = abertura.Valor.Should().BeOfType<AberturaDoConflito.Texto>().Which.Arquivo;
        var modelo = carregado.AlteracoesDoCommit!.Comparar();

        var mudanca = modelo.Segmentos.Where(s => !s.Igual).Should().ContainSingle().Which;
        modelo.Esq.Skip(mudanca.EIni).Take(mudanca.ELen).Should().Equal("PRODUTO_RESTRITO_NAO_ENVIADO");
        modelo.Dir.Skip(mudanca.DIni).Take(mudanca.DLen).Should().Equal("PEDIDO_MSG_NOVA");

        _git.Comandos.Should().NotContain(c => c.Contains(" blame ", StringComparison.Ordinal));
        _git.Zerar();
        var origens = await servico.LerOrigensAsync(_repo.Caminho, carregado);
        origens.Atual.Single(b => b.Inicio <= 2 && b.Fim >= 2).Commit.Resumo.Should().Be("versao de destino");
        origens.Entrando.Single(b => b.Inicio <= 2 && b.Fim >= 2).Commit.Resumo.Should().Be("outra atividade");
        origens.Entrando.Single(b => b.Inicio <= 3 && b.Fim >= 3).Commit.Resumo.Should().Be("correcao");
        origens.Base.Single(b => b.Inicio <= 3 && b.Fim >= 3).Commit.Resumo.Should().Be("versao antiga");
        origens.Recebido!.Resumo.Should().Be("correcao");
        _git.Comandos.Should().HaveCount(6);
        _git.Comandos.Count(c => c.Contains(" blame ", StringComparison.Ordinal)).Should().Be(3);
        File.ReadAllBytes(arquivo).Should().Equal(antes);
    }

    [Fact]
    public void Lote_de_estagios_le_ids_e_conteudo_e_confere_com_o_indice()
    {
        var saida = Encoding.UTF8.GetBytes("aaa blob 2\nx\n\n:2:a.txt missing\nccc blob 7\nação\n\n");

        var estagios = EstagiosDoConflito.Ler(saida)!;

        estagios[0].Id.Should().Be("aaa");
        Encoding.UTF8.GetString(estagios[0].Conteudo!).Should().Be("x\n");
        estagios[1].Should().Be(new Estagio(null, null), "o lado sem o arquivo");
        Encoding.UTF8.GetString(estagios[2].Conteudo!).Should().Be("ação\n");
        EstagiosDoConflito.Conferem("100644 aaa 1\ta.txt\0100644 ccc 3\ta.txt\0", estagios).Should().BeTrue();
        EstagiosDoConflito.Conferem("100644 aaa 1\ta.txt\0100644 ddd 3\ta.txt\0", estagios).Should().BeFalse("o índice mudou entre as leituras");
        EstagiosDoConflito.Conferem("100644 aaa 1\ta.txt\0100644 bbb 2\ta.txt\0100644 ccc 3\ta.txt\0", estagios).Should().BeFalse();
        EstagiosDoConflito.Ler(Encoding.UTF8.GetBytes("aaa blob 99\ncurto\n")).Should().BeNull("saída cortada não vale");
        EstagiosDoConflito.PodeLerEmLote("a\nb.txt").Should().BeFalse();
    }

    [Fact]
    public async Task Excluido_de_um_lado_abre_a_escolha_sem_merge_file()
    {
        MergeComConflitos();
        var servico = new ServicoConflito(_git);
        var readme = (await servico.ListarAsync(_repo.Caminho)).Valor.Single(x => x.Caminho == "README.md");
        _git.Zerar();

        var abertura = await servico.AbrirAsync(_repo.Caminho, readme);

        var previa = abertura.Valor.Should().BeOfType<AberturaDoConflito.Escolha>().Which.Previa;
        previa.Forma.Should().Be(FormaDeResolver.ManterOuExcluir);
        _git.Comandos.Should().NotContain(c => c.Contains("merge-file", StringComparison.Ordinal));
        (await servico.ResolverAsync(_repo.Caminho, previa, LadoEscolhido.Manter)).EhOk.Should().BeTrue();
    }

    [Fact]
    public async Task Lados_sao_lidos_de_novo_quando_a_operacao_muda()
    {
        MergeComConflitos();
        var servico = new ServicoConflito(_git);
        var a = (await servico.ListarAsync(_repo.Caminho)).Valor.Single(x => x.Caminho == "a.txt");
        (await servico.AbrirAsync(_repo.Caminho, a)).Valor.Should().BeOfType<AberturaDoConflito.Texto>()
            .Which.Arquivo.Lados.Operacao.Should().Be("merge");

        _repo.Rodar("merge", "--abort");
        _repo.Rodar("checkout", "outra");
        var rebase = () => _repo.Rodar("rebase", "main");
        rebase.Should().Throw<InvalidOperationException>();
        var conflito = (await servico.ListarAsync(_repo.Caminho)).Valor.First(x => x.CodigoStatus == "UU");

        (await servico.AbrirAsync(_repo.Caminho, conflito)).Valor.Should().BeOfType<AberturaDoConflito.Texto>()
            .Which.Arquivo.Lados.Operacao.Should().Be("rebase", "o contexto (HEAD e referências da operação) mudou");
    }

    [Fact]
    public async Task Arquivo_que_mudou_depois_da_leitura_nao_abre()
    {
        MergeComConflitos();
        var servico = new ServicoConflito(_git);
        var a = (await servico.ListarAsync(_repo.Caminho)).Valor.Single(x => x.Caminho == "a.txt");
        _repo.Rodar("add", "--", "a.txt");

        (await servico.AbrirAsync(_repo.Caminho, a)).EhOk.Should().BeFalse("o arquivo já não está em conflito no índice");
    }
}
