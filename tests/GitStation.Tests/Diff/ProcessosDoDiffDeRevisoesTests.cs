using System.Text;

namespace GitStation.Tests.Diff;

/// <summary>Processos de git que a prévia de um arquivo de commit dispara: medir antes de ler e ler os dois lados num lote só.</summary>
public sealed class ProcessosDoDiffDeRevisoesTests : IDisposable
{
    const string Medir = "cat-file --batch-check=%(objecttype) %(objectsize)";
    const string LerEmLote = "cat-file --batch";
    const string LerBlob = "cat-file blob";

    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly GitGravado _git = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    /// <summary>Grava o comando e as duas primeiras palavras dele; pode recusar o lote ou cancelar ao ver um comando.</summary>
    sealed class GitGravado(IGit git) : IGit
    {
        public List<string> Comandos { get; } = [];

        public bool RecusarLote { get; set; }

        public (string Comando, CancellationTokenSource Cancelar)? CancelarAoVer { get; set; }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            var comando = Gravar(args);
            if (RecusarLote && comando == LerEmLote) return Task.FromResult(new SaidaProcesso(128, [], "fatal: recusado"u8.ToArray(), TimeSpan.Zero));
            return git.ExecutarBrutoAsync(args, cancelar);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Gravar(args);
            return git.ExecutarAsync(args, cancelar);
        }

        string Gravar(GitArgs args)
        {
            var comando = args.Argumentos[0] == "cat-file" && args.Argumentos.Count > 1 && args.Argumentos[1].StartsWith("--batch", StringComparison.Ordinal)
                ? $"cat-file {args.Argumentos[1]}" : string.Join(' ', args.Argumentos.Take(2));
            Comandos.Add(comando);
            if (CancelarAoVer is { } alvo && alvo.Comando == comando) alvo.Cancelar.Cancel();
            return comando;
        }
    }

    void Gravar(string arquivo, byte[] bytes) => File.WriteAllBytes(Path.Combine(_repo.Caminho, arquivo), bytes);

    string Commitar(string mensagem)
    {
        _repo.Rodar("add", "-A");
        _repo.Rodar("commit", "-m", mensagem);
        return _repo.Rodar("rev-parse", "HEAD");
    }

    async Task<ModeloDiff> Montar(ArquivoAlterado arquivo, RevisoesDoDiff revisoes, IGit? git = null)
    {
        var resultado = await new ServicoDiff(git ?? _git).MontarRevisoesAsync(_repo.Caminho, arquivo, revisoes);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        return resultado.Valor;
    }

    [Fact]
    public async Task Arquivo_modificado_mede_e_le_os_dois_lados_em_dois_processos()
    {
        Gravar("acentuação.txt", Encoding.UTF8.GetBytes("linha um\r\ncoração\r\n"));
        var antes = Commitar("base");
        Gravar("acentuação.txt", Encoding.UTF8.GetBytes("linha um\r\nação\r\nnova\r\n"));
        var depois = Commitar("muda");

        foreach (var revisoes in new[] { new RevisoesDoDiff(depois), new RevisoesDoDiff(depois, antes) })
        {
            _git.Comandos.Clear();
            var modelo = await Montar(new("acentuação.txt", TipoAlteracao.Modificado), revisoes);

            _git.Comandos.Should().Equal(Medir, LerEmLote);
            modelo.Esq.Should().Equal("linha um", "coração");
            modelo.Dir.Should().Equal("linha um", "ação", "nova");
            modelo.RevisaoEsquerda.Should().Be(revisoes.Antes ?? depois + "^1");
            modelo.RevisaoDireita.Should().Be(depois);
        }
    }

    [Theory]
    [InlineData("texto")]
    [InlineData("binario")]
    [InlineData("renomeado")]
    public async Task Lote_recusado_volta_para_a_leitura_por_lado_com_o_mesmo_resultado(string caso)
    {
        var (arquivo, revisoes) = PrepararCaso(caso);
        var recusado = new GitGravado(GitDeTeste.Criar()) { RecusarLote = true };

        var emLote = await Montar(arquivo, revisoes);
        var porLado = await Montar(arquivo, revisoes, recusado);

        _git.Comandos.Should().Equal(Medir, LerEmLote);
        recusado.Comandos.Should().Equal(Medir, LerEmLote, LerBlob, LerBlob);
        emLote.Should().BeEquivalentTo(porLado);
        emLote.Motivo.Should().Be(caso == "binario" ? SemTexto.Binario : SemTexto.Nao);
    }

    (ArquivoAlterado Arquivo, RevisoesDoDiff Revisoes) PrepararCaso(string caso)
    {
        if (caso == "binario")
        {
            Gravar("dados.bin", [0, 1, 2, 3]);
            Commitar("base");
            Gravar("dados.bin", [0, 1, 2, 4, 5]);
            return (new("dados.bin", TipoAlteracao.Modificado), new(Commitar("muda")));
        }
        _repo.Commitar("antigo.txt", "um\ndois\n", "base");
        if (caso == "renomeado")
        {
            _repo.Rodar("mv", "antigo.txt", "novo.txt");
            File.AppendAllText(Path.Combine(_repo.Caminho, "novo.txt"), "três\n");
            return (new("novo.txt", TipoAlteracao.Renomeado, "antigo.txt"), new(Commitar("renomeia")));
        }
        _repo.Commitar("antigo.txt", "um\nDOIS\n", "muda");
        return (new("antigo.txt", TipoAlteracao.Modificado), new(_repo.Rodar("rev-parse", "HEAD")));
    }

    [Fact]
    public async Task Arquivo_adicionado_ou_excluido_mede_e_le_so_o_lado_que_existe()
    {
        _repo.Commitar("novo.txt", "novo\n", "adiciona");
        var adicionou = _repo.Rodar("rev-parse", "HEAD");
        _repo.Rodar("rm", "-q", "--", "novo.txt");
        var excluiu = Commitar("exclui");

        var novo = await Montar(new("novo.txt", TipoAlteracao.Adicionado), new(adicionou));
        _git.Comandos.Should().Equal(Medir, LerBlob);
        _git.Comandos.Clear();
        var excluido = await Montar(new("novo.txt", TipoAlteracao.Excluido), new(excluiu));

        _git.Comandos.Should().Equal(Medir, LerBlob);
        novo.Esquerda.Should().BeNull();
        novo.Dir.Should().Equal("novo");
        excluido.Esq.Should().Equal("novo");
        excluido.Direita.Should().BeNull();
    }

    [Fact]
    public async Task Lado_ausente_nao_usa_o_lote_e_devolve_o_erro_da_leitura()
    {
        _repo.Commitar("a.txt", "a\n", "base");
        _repo.Commitar("a.txt", "b\n", "muda");
        var depois = _repo.Rodar("rev-parse", "HEAD");

        var resultado = await new ServicoDiff(_git).MontarRevisoesAsync(_repo.Caminho,
            new("a.txt", TipoAlteracao.Renomeado, "nao-existe.txt"), new(depois));

        resultado.EhOk.Should().BeFalse();
        _git.Comandos.Should().Equal(Medir, LerBlob, LerBlob);
    }

    [Fact]
    public async Task Stash_le_o_modificado_em_lote_e_o_nao_rastreado_no_terceiro_pai()
    {
        _repo.Commitar("a.txt", "a\n", "base");
        Gravar("a.txt", "a2\n"u8.ToArray());
        Gravar("solto.txt", "solto\n"u8.ToArray());
        _repo.Rodar("stash", "push", "-u");
        var revisoes = new RevisoesDoDiff(_repo.Rodar("rev-parse", "refs/stash"), Stash: true);

        var modificado = await Montar(new("a.txt", TipoAlteracao.Modificado), revisoes);
        _git.Comandos.Should().Equal(Medir, LerEmLote);
        var solto = await Montar(new("solto.txt", TipoAlteracao.Adicionado), revisoes);

        modificado.Esq.Should().Equal("a");
        modificado.Dir.Should().Equal("a2");
        solto.Dir.Should().Equal("solto");
        solto.RevisaoDireita.Should().EndWith("^3");
    }

    [Fact]
    public async Task Cancelar_durante_a_medicao_nao_le_nenhum_lado()
    {
        _repo.Commitar("a.txt", "a\n", "base");
        _repo.Commitar("a.txt", "b\n", "muda");
        var depois = _repo.Rodar("rev-parse", "HEAD");
        using var cancelar = new CancellationTokenSource();
        _git.CancelarAoVer = (Medir, cancelar);

        var montar = () => new ServicoDiff(_git).MontarRevisoesAsync(_repo.Caminho, new("a.txt", TipoAlteracao.Modificado), new(depois), cancelar.Token);

        await montar.Should().ThrowAsync<OperationCanceledException>();
        _git.Comandos.Should().Equal(Medir);
    }
}
