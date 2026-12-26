using System.Collections;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using DiffPlex;

namespace GitStation.Tests.Diff;

/// <summary>
/// Um bloco com poucas linhas de um lado e muitas do outro (arquivo que cresceu ao lado de uma linha alterada) não pode
/// custar o quadrado das linhas novas, nem mudar os blocos: a referência é o DiffPlex, que os calculava antes.
/// </summary>
public sealed class DiffQueCresceTests
{
    static readonly string[] _codigo = ["", "}", "    }", "\t}", "{", "a", "b", "  b", "c d", "c  d", "e", "f"];

    [Theory]
    [InlineData(2, 6)]
    [InlineData(3, 4)]
    public void Blocos_sao_os_do_DiffPlex_em_todos_os_textos_pequenos(int letras, int tamanho)
    {
        var textos = Textos(letras, tamanho).ToArray();
        foreach (var a in textos)
        {
            foreach (var b in textos) Conferir(a, b);
        }
    }

    [Fact]
    public void Blocos_sao_os_do_DiffPlex_em_textos_aleatorios()
    {
        var sorteio = new Random(28);
        for (var caso = 0; caso < 6000; caso++)
        {
            var letras = sorteio.Next(1, 40);
            Conferir(Sortear(sorteio, sorteio.Next(0, 60), letras), Sortear(sorteio, sorteio.Next(0, caso % 4 == 0 ? 400 : 60), letras));
        }
    }

    [Fact]
    public void Modelos_aleatorios_sao_os_da_versao_anterior()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64) return;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var sorteio = new Random(2028);
        var construtor = new ConstrutorDiff();
        for (var caso = 0; caso < 3000; caso++)
        {
            var antes = Codigo(sorteio, sorteio.Next(0, 40)).ToList();
            var depois = Editar(sorteio, antes);
            var modelo = construtor.Construir(Arquivo(sorteio, antes), Arquivo(sorteio, depois));
            hash.AppendData(Encoding.UTF8.GetBytes(Descrever(modelo)));
        }
        Convert.ToHexString(hash.GetHashAndReset())[..16].Should().Be("FD335D2A74278975", "é o resumo dos mesmos 3.000 modelos calculados pelo DiffPlex");
    }

    [Theory]
    [InlineData(20_000, false)]
    [InlineData(20_000, true)]
    [InlineData(200_000, false)]
    [InlineData(200_000, true)]
    public void Trabalho_acompanha_as_linhas_novas_e_nao_o_quadrado_delas(int novas, bool remocao)
    {
        string[] poucas = ["antiga 1", "}", "antiga 2", "", "antiga 3"];
        var muitas = Enumerable.Range(0, novas).Select(i => i % 5 == 0 ? "}" : i % 7 == 0 ? "" : $"nova {i}").ToArray();
        var edicao = remocao ? new EdicaoMinima(muitas, poucas) : new EdicaoMinima(poucas, muitas);

        var blocos = edicao.Calcular();

        blocos.Sum(b => remocao ? b.ALen : b.BLen).Should().Be(novas - 2, "só a chave e a linha vazia continuam");
        edicao.Passos.Should().BePositive().And.BeLessThan(20L * novas, "o DiffPlex percorreria perto de {0:N0} diagonais", (long)novas * novas / 4);
    }

    [Fact]
    public void Texto_trocado_por_outro_sem_linha_comum_nao_precisa_de_busca()
    {
        var edicao = new EdicaoMinima([.. Enumerable.Range(0, 5000).Select(i => $"a{i}")], [.. Enumerable.Range(0, 7000).Select(i => $"b{i}")]);

        edicao.Calcular().Should().Equal(new Bloco(0, 5000, 0, 7000));
        edicao.Passos.Should().Be(0);
    }

    [Fact]
    public void Cancelar_interrompe_a_comparacao_das_linhas()
    {
        using var fonte = new CancellationTokenSource();
        var antes = new LinhasQueCancelam(["x", "}", "y"], fonte);

        var comparar = () => BlocosDiff.Entre(antes, ["}", "a", "}", "b"], fonte.Token);

        comparar.Should().Throw<OperationCanceledException>().Which.CancellationToken.Should().Be(fonte.Token);
    }

    [Fact]
    public void Cancelar_durante_o_motor_nativo_nao_monta_o_modelo()
    {
        using var fonte = new CancellationTokenSource();
        var direita = ArquivoTexto.DeTexto("a\nB\nc\n");
        var esquerda = ArquivoTexto.DeTexto("a\nb\nc\n");

        var construir = () => new ConstrutorDiff().Construir(esquerda with { Linhas = new LinhasQueCancelam(esquerda.Linhas, fonte) }, direita, fonte.Token);

        construir.Should().Throw<OperationCanceledException>();
    }

    static void Conferir(string[] a, string[] b)
    {
        var esperado = PeloDiffPlex(a, b);
        var blocos = BlocosDiff.Entre(a, b);
        if (!blocos.SequenceEqual(esperado))
            blocos.Should().Equal(esperado, $"[{string.Join(',', a)}] x [{string.Join(',', b)}]");
    }

    static List<Bloco> PeloDiffPlex(string[] a, string[] b)
    {
        var prefixo = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
        var sufixo = a.Skip(prefixo).Reverse().Zip(b.Skip(prefixo).Reverse()).TakeWhile(p => p.First == p.Second).Count();
        var (meioA, meioB) = (a[prefixo..^sufixo], b[prefixo..^sufixo]);
        if (meioA.Length == 0 && meioB.Length == 0) return [];
        if (meioA.Length == 0 || meioB.Length == 0) return [new(prefixo, meioA.Length, prefixo, meioB.Length)];
        return new Differ().CreateDiffs("a", "b", false, false, new Separado(meioA, meioB)).DiffBlocks
            .Select(d => new Bloco(d.DeleteStartA + prefixo, d.DeleteCountA, d.InsertStartB + prefixo, d.InsertCountB)).ToList();
    }

    static IEnumerable<string[]> Textos(int letras, int tamanho)
    {
        IEnumerable<string[]> atual = [[]];
        for (var n = 0; n <= tamanho; n++)
        {
            foreach (var texto in atual) yield return texto;
            atual = atual.SelectMany(t => Enumerable.Range(0, letras).Select(l => (string[])[.. t, $"{l}"])).ToArray();
        }
    }

    static string[] Sortear(Random sorteio, int linhas, int letras) =>
        Enumerable.Range(0, linhas).Select(_ => $"{sorteio.Next(letras)}").ToArray();

    static IEnumerable<string> Codigo(Random sorteio, int linhas) =>
        Enumerable.Range(0, linhas).Select(_ => _codigo[sorteio.Next(_codigo.Length)]);

    /// <summary>Troca, insere, remove e reindenta; às vezes acrescenta muitas linhas de uma vez.</summary>
    static List<string> Editar(Random sorteio, List<string> antes)
    {
        var depois = antes.ToList();
        for (var i = sorteio.Next(0, 8); i > 0; i--)
        {
            var onde = sorteio.Next(depois.Count + 1);
            var linha = _codigo[sorteio.Next(_codigo.Length)];
            switch (sorteio.Next(5))
            {
                case 0: depois.Insert(onde, linha); break;
                case 1 when onde < depois.Count: depois.RemoveAt(onde); break;
                case 2 when onde < depois.Count: depois[onde] = linha + sorteio.Next(3); break;
                case 3 when onde < depois.Count: depois[onde] = "  " + depois[onde]; break;
                case 4: depois.InsertRange(onde, Codigo(sorteio, sorteio.Next(60)).ToList()); break;
            }
        }
        return depois;
    }

    /// <summary>LF, CRLF ou misturado, com ou sem BOM e com ou sem a última quebra.</summary>
    static ArquivoTexto Arquivo(Random sorteio, List<string> linhas)
    {
        var fim = sorteio.Next(4);
        var texto = string.Concat(linhas.Select(l => l + (fim == 0 || (fim == 1 && sorteio.Next(2) == 0) ? "\r\n" : "\n")));
        if (texto.Length > 0 && sorteio.Next(3) == 0) texto = texto.TrimEnd('\n').TrimEnd('\r');
        return ArquivoTexto.DeTexto(texto, temBom: sorteio.Next(5) == 0);
    }

    static string Descrever(ModeloDiff m) => $"{m.SoFimDeLinha} {m.SoEspaco}\n" + string.Concat(m.Segmentos.Select(s =>
        $"{s.Igual} {s.EIni} {s.ELen} {s.DIni} {s.DLen}\n" + string.Concat(s.Pares.Select(p =>
            $"{p.Esq} {p.Dir} {p.Tipo} {Trechos(p.PalavrasEsq)} {Trechos(p.PalavrasDir)}\n"))));

    static string Trechos(IReadOnlyList<Trecho> trechos) => string.Join(';', trechos.Select(t => $"{t.Inicio}+{t.Tamanho}"));

    /// <summary>Cancela na primeira leitura, para o teste não depender do relógio.</summary>
    sealed class LinhasQueCancelam(IReadOnlyList<string> linhas, CancellationTokenSource fonte) : IReadOnlyList<string>
    {
        public int Count => linhas.Count;

        public string this[int index]
        {
            get
            {
                fonte.Cancel();
                return linhas[index];
            }
        }

        public IEnumerator<string> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    sealed class Separado(string[] a, string[] b) : IChunker
    {
        public IReadOnlyList<string> Chunk(string str) => str == "a" ? a : b;
    }
}
