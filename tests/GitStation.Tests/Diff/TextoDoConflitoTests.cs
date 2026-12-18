using System.Text;

namespace GitStation.Tests.Diff;

public sealed class TextoDoConflitoTests : IDisposable
{
    const string Nome = "arquivo.txt";
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly ServicoConflito _servico = new(GitDeTeste.Criar());
    string Caminho => Path.Combine(_repo.Caminho, Nome);

    public void Dispose() => _repo.Dispose();

    async Task<ArquivoEmConflito> AbrirAsync()
    {
        var arquivo = (await _servico.ListarAsync(_repo.Caminho)).Valor.Single();
        var abertura = (await _servico.AbrirAsync(_repo.Caminho, arquivo)).Valor;
        return abertura.Should().BeOfType<AberturaDoConflito.Texto>().Which.Arquivo;
    }

    void CriarConflito(string estilo, int tamanho)
    {
        var separacao = string.Concat(Enumerable.Range(1, 16).Select(n => $"contexto {n}\n"));
        _repo.Commitar(".gitattributes", $"{Nome} conflict-marker-size={tamanho}\n", "atributos");
        _repo.Commitar(Nome, $"inicio\nbase A\n{separacao}base B\nfim\n", "base");
        _repo.Rodar("checkout", "-b", "outra");
        _repo.Commitar(Nome, $"inicio\noutra A\n{separacao}outra B\nfim\nz juntado pelo Git\n", "outra");
        _repo.Rodar("checkout", "main");
        _repo.Commitar(Nome, $"inicio\nmain A\n{separacao}main B\nfim\n", "main");
        var aplicar = () => _repo.Rodar("-c", $"merge.conflictStyle={estilo}", "cherry-pick", "outra");
        aplicar.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("merge", 7)]
    [InlineData("diff3", 13)]
    [InlineData("zdiff3", 5)]
    public async Task Cherry_pick_mantem_a_resolucao_parcial_e_os_trechos_gravados_pelo_git(string estilo, int tamanho)
    {
        CriarConflito(estilo, tamanho);
        var marcadores = new string('<', tamanho);
        var linhas = File.ReadAllLines(Caminho).ToList();
        linhas.Count(linha => linha.StartsWith(marcadores, StringComparison.Ordinal)).Should().Be(2);
        var primeiro = linhas.FindIndex(linha => linha.StartsWith(marcadores, StringComparison.Ordinal));
        var fim = linhas.FindIndex(linha => linha.StartsWith(new string('>', tamanho), StringComparison.Ordinal));
        linhas.RemoveRange(primeiro, fim - primeiro + 1);
        linhas.Insert(primeiro, "resolução manual A");
        File.WriteAllLines(Caminho, linhas);

        var arquivo = await AbrirAsync();
        var conflito = arquivo.Juncao.Conflitos.Should().ContainSingle().Which;
        conflito.Atual.Should().Equal("main B");
        conflito.Entrando.Should().Equal("outra B");
        conflito.Base.Should().Equal(estilo == "merge" ? [] : new[] { "base B" });
        arquivo.Origem.Should().Contain("base B");
        arquivo.Juncao.Resultado.Should().ContainInOrder("resolução manual A", JuncaoConflito.TextoDaMarca(1, 1), "z juntado pelo Git");
        var resultado = arquivo.Juncao.Resultado.SelectMany(linha => linha == JuncaoConflito.TextoDaMarca(1, 1) ? conflito.Entrando : [linha]).ToList();
        (await _servico.GravarAsync(_repo.Caminho, arquivo, resultado)).EhOk.Should().BeTrue();
        File.ReadAllLines(Caminho).Should().Equal(resultado);
        _repo.Rodar("ls-files", "-u").Should().BeEmpty();
    }

    [Theory]
    [InlineData("merge")]
    [InlineData("diff3")]
    [InlineData("zdiff3")]
    public async Task Junta_substituicao_e_remocao_vizinhas_ao_abrir_e_grava_o_resultado_sem_edicao_manual(string estilo)
    {
        const string baseDoArquivo = "inicio \nimprimeTotal();\nif (temTitulo) {\n    imprimeTitulo();\n}\nfim\n";
        _repo.Commitar(Nome, baseDoArquivo, "base");
        _repo.Rodar("checkout", "-b", "outra");
        _repo.Commitar(Nome, baseDoArquivo.Replace("imprimeTotal();", "imprimeTotalADireita();", StringComparison.Ordinal), "alinha total");
        _repo.Rodar("checkout", "main");
        _repo.Commitar(Nome, "inicio \nimprimeTotal();\nfim\n", "remove titulo");
        var aplicar = () => _repo.Rodar("-c", $"merge.conflictStyle={estilo}", "cherry-pick", "outra");
        aplicar.Should().Throw<InvalidOperationException>();
        // Um editor externo pode remover os espaços finais do contexto e manter os marcadores.
        var linhasDoDisco = File.ReadAllLines(Caminho);
        linhasDoDisco[0] = "inicio";
        File.WriteAllLines(Caminho, linhasDoDisco);
        var bytesAntes = File.ReadAllBytes(Caminho);

        var arquivo = await AbrirAsync();
        arquivo.Juncao.Conflitos.Should().BeEmpty();
        arquivo.Juncao.Resultado.Should().Equal("inicio", "imprimeTotalADireita();", "fim");
        File.ReadAllBytes(Caminho).Should().Equal(bytesAntes);
        _repo.Rodar("ls-files", "-u").Should().NotBeEmpty();

        (await _servico.GravarAsync(_repo.Caminho, arquivo, arquivo.Juncao.Resultado)).EhOk.Should().BeTrue();
        File.ReadAllLines(Caminho).Should().Equal(arquivo.Juncao.Resultado);
        _repo.Rodar("ls-files", "-u").Should().BeEmpty();
    }

    [Fact]
    public async Task Marcador_incompleto_fica_no_texto_e_impede_marcar_resolvido()
    {
        CriarConflito("merge", 7);
        string[] editado = ["inicio", "<<<<<<< HEAD", "edição parcial", ">>>>>>> outra", "fim"];
        File.WriteAllLines(Caminho, editado);

        var arquivo = await AbrirAsync();
        arquivo.Juncao.Conflitos.Should().BeEmpty();
        arquivo.Juncao.Resultado.Should().Equal(editado);
        (await _servico.GravarAsync(_repo.Caminho, arquivo, arquivo.Juncao.Resultado)).EhOk.Should().BeFalse();
        File.ReadAllLines(Caminho).Should().Equal(editado);
        _repo.Rodar("ls-files", "-u").Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("edição externa\r\nlinha igual\r\nlinha igual\nsem quebra")]
    [InlineData("")]
    [InlineData("\r\n")]
    public async Task Marca_como_resolvido_sem_regravar_arquivo_ja_editado(string conteudo)
    {
        CriarConflito("merge", 7);
        var bytes = Encoding.UTF8.GetBytes(conteudo);
        File.WriteAllBytes(Caminho, bytes);

        var arquivo = await AbrirAsync();
        arquivo.Juncao.Conflitos.Should().BeEmpty();
        var linhasDoEditor = string.Join('\n', arquivo.Juncao.Resultado).Split('\n');
        (await _servico.GravarAsync(_repo.Caminho, arquivo, linhasDoEditor)).EhOk.Should().BeTrue();
        File.ReadAllBytes(Caminho).Should().Equal(bytes);
        _repo.Rodar("ls-files", "-u").Should().BeEmpty();
    }

    [Fact]
    public async Task Exporta_o_arquivo_em_conflito_com_os_marcadores_e_os_bytes_do_disco()
    {
        CriarConflito("diff3", 13);
        var edicao = Codificacoes.Windows1252.GetBytes("resolução parcial\r\n");
        var bytes = edicao.Concat(File.ReadAllBytes(Caminho)).ToArray();
        File.WriteAllBytes(Caminho, bytes);
        var indice = _repo.Rodar("ls-files", "-u");
        var destino = Path.Combine(_repo.Raiz, "arquivo-00000000.txt");

        (await _servico.ExportarAsync(_repo.Caminho, Nome, destino)).EhOk.Should().BeTrue();

        File.ReadAllBytes(destino).Should().Equal(bytes);
        File.ReadAllBytes(Caminho).Should().Equal(bytes);
        _repo.Rodar("ls-files", "-u").Should().Be(indice);
        _repo.Rodar("rev-parse", "CHERRY_PICK_HEAD").Should().Be(_repo.Rodar("rev-parse", "outra"));
    }

    [Fact]
    public async Task Recusa_exportar_sobre_a_origem_ou_quando_o_arquivo_sumiu()
    {
        CriarConflito("merge", 7);
        var bytes = File.ReadAllBytes(Caminho);
        (await _servico.ExportarAsync(_repo.Caminho, Nome, Caminho)).EhOk.Should().BeFalse();
        File.ReadAllBytes(Caminho).Should().Equal(bytes);
        File.Delete(Caminho);
        var destino = Path.Combine(_repo.Raiz, "arquivo-00000000.txt");

        (await _servico.ExportarAsync(_repo.Caminho, Nome, destino)).EhOk.Should().BeFalse();
        File.Exists(destino).Should().BeFalse();
    }
}
