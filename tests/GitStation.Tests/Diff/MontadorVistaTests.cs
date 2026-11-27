namespace GitStation.Tests.Diff;

public class MontadorVistaTests
{
    static readonly ConstrutorDiff _construtor = new();

    static string Linhas(int n, string fim = "\n") => string.Concat(Enumerable.Range(1, n).Select(i => $"linha {i}{fim}"));

    static ModeloDiff Modelo(string a, string b) => _construtor.Construir(ArquivoTexto.DeTexto(a), ArquivoTexto.DeTexto(b));

    static VistaDiff Vista(ModeloDiff m, bool ignorar = true, bool recolher = true, params int[] abertos) =>
        new MontadorVista(m, ignorar, recolher, abertos.ToHashSet()).Montar();

    [Fact]
    public void Recolhe_o_trecho_igual_e_mostra_quantas_linhas_escondeu()
    {
        var v = Vista(Modelo(Linhas(100), Linhas(100).Replace("linha 50\n", "linha X\n")));

        var dobras = v.Dir.Where(l => l.Tipo == TipoLinha.Dobra).ToList();
        dobras.Select(l => l.Escondidas).Should().Equal(46, 47);
        dobras[0].Texto.Should().Contain("46 linhas iguais").And.Contain("clique para mostrar");
        v.Dir.Should().HaveCount(9); // dobra + 3 de contexto, a mudança, 3 de contexto + dobra
    }

    [Fact]
    public void Dobra_parcial_conserva_a_chave_ao_expandir_ambos_os_lados()
    {
        var modelo = Modelo(Linhas(100), Linhas(100));
        var vista = new MontadorVista(modelo, true, true, new HashSet<int>(), expansoes:
            new Dictionary<int, (int, int)> { [0] = (20, 20) }).Montar();
        var dobra = vista.Dir.Single(l => l.Tipo == TipoLinha.Dobra);
        dobra.Dobra.Should().Be(0);
        dobra.PrimeiraEscondida.Should().Be(20);
        dobra.Escondidas.Should().Be(60);
    }

    [Fact]
    public void Identifica_as_linhas_do_bloco_que_mudou_de_posicao()
    {
        var vista = Vista(Modelo("a\nb\nc\nd\ne\nf", "c\nd\ne\na\nb\nf"), recolher: false);
        vista.Esq.Should().Contain(l => l.Texto == "a" && l.Nota == "Movido para a linha 4");
        vista.Dir.Should().Contain(l => l.Texto == "b" && l.Nota == "Movido da linha 2");
    }

    [Fact]
    public void Leitor_identifica_operacao_numero_original_e_texto()
    {
        var vista = Vista(Modelo("a\nb\nc", "a\nB\nc"));
        var texto = LeituraDoDiff.Descrever(vista, 0);
        texto.Should().Contain("Mudança 1 de 1").And.Contain("Removida, linha 2. b").And.Contain("Adicionada, linha 2. B");
    }

    [Fact]
    public void Numeros_sao_as_linhas_reais_de_cada_lado()
    {
        var antes = Linhas(30);
        var depois = antes.Replace("linha 15\n", "nova a\nnova b\nnova c\nlinha 15\n");

        var v = Vista(Modelo(antes, depois), recolher: false);

        v.Esq.Should().HaveCount(33);
        v.Dir.Should().HaveCount(33);
        v.Esq.Where(l => l.Numero > 0).Select(l => l.Numero).Should().Equal(Enumerable.Range(1, 30));
        v.Esq.Skip(14).Take(3).Should().OnlyContain(l => l.Numero == 0 && l.Tipo == TipoLinha.EspacoDaMudanca);
        v.Esq[17].Numero.Should().Be(15);
        v.Dir[17].Numero.Should().Be(18);
        v.Dir.Select(l => l.Numero).Should().Equal(Enumerable.Range(1, 33));
        v.Dir[14].Tipo.Should().Be(TipoLinha.Adicionada);
        v.Dir[14].Palavras.Should().Equal(new Trecho(0, 6));
        v.Adicionadas.Should().Be(3);
        v.Removidas.Should().Be(0);
    }

    [Fact]
    public void Abrir_um_trecho_mostra_as_linhas_dele()
    {
        var m = Modelo(Linhas(100), Linhas(100).Replace("linha 50\n", "linha X\n"));
        var dobra = Vista(m).Dir.First(l => l.Tipo == TipoLinha.Dobra);

        var aberta = Vista(m, abertos: dobra.Dobra);

        aberta.Dir.Count(l => l.Tipo == TipoLinha.Dobra).Should().Be(1);
        aberta.Dir.Should().Contain(l => l.Numero == 20);
    }

    [Fact]
    public void Ignorar_tira_da_contagem_e_deixa_so_a_dica_na_margem()
    {
        var m = Modelo(Linhas(40, "\r\n"), Linhas(40, "\r\n").Replace("linha 10\r\n", "linha 10\n").Replace("linha 20\r\n", "linha VINTE\r\n"));

        var ligado = Vista(m, ignorar: true, recolher: false);
        var desligado = Vista(m, ignorar: false, recolher: false);

        ligado.Blocos.Should().ContainSingle();
        ligado.Dir[9].Should().Match<LinhaVista>(l => l.Tipo == TipoLinha.Igual && l.SoDica && l.Trivial == Trivial.FimDeLinha);
        desligado.Blocos.Should().HaveCount(2);
        desligado.Dir[9].Should().Match<LinhaVista>(l => l.Tipo == TipoLinha.Invisivel && !l.SoDica && l.Nota == "fim de linha CRLF → LF");
        desligado.Blocos[0].Motivo.Should().Contain("só fim de linha (CRLF → LF)");
    }

    [Fact]
    public void Linhas_ignoradas_nao_quebram_o_recolhimento()
    {
        var m = Modelo(Linhas(100), Linhas(100).Replace("linha 50\n", "linha  50\n"));

        var v = Vista(m);

        v.Blocos.Should().BeEmpty();
        v.Dir.Should().ContainSingle().Which.Tipo.Should().Be(TipoLinha.Dobra);
    }

    [Fact]
    public void Barra_r_solto_no_meio_da_linha_nao_quebra_o_alinhamento()
    {
        var v = Vista(Modelo("a\rb\n", "a\rb\n"), recolher: false);

        v.Dir[0].Texto.Should().NotContain("\r");
    }

    [Fact]
    public void Linha_do_arquivo_e_linha_do_painel_vao_e_voltam_mesmo_dentro_de_dobra()
    {
        var v = Vista(Modelo(Linhas(100), Linhas(100).Replace("linha 50\n", "linha X\n")));

        var indiceDobra = v.Dir.ToList().FindIndex(l => l.Tipo == TipoLinha.Dobra);
        v.LinhaDoPainelDireito(20).Should().Be(indiceDobra);
        v.LinhaDoArquivo(indiceDobra).Should().Be(v.Dir[indiceDobra].PrimeiraEscondida);
    }

    [Fact]
    public void Ancoras_crescem_nos_dois_lados_e_terminam_no_total()
    {
        var v = Vista(Modelo(Linhas(60), Linhas(60).Replace("linha 30\n", "a\nb\nc\n")));

        v.Ancoras.Zip(v.Ancoras.Skip(1)).Should().OnlyContain(p => p.First[0] <= p.Second[0] && p.First[1] <= p.Second[1]);
        v.Ancoras[^1].Should().Equal(v.Esq.Count, v.Dir.Count);
    }
}
