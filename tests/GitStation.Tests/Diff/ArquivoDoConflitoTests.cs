using GitStation.Core.Interacao;

namespace GitStation.Tests.Diff;

public sealed class ArquivoDoConflitoTests
{
    [Fact]
    public void Le_codigo_e_caminho_e_poe_os_conflitos_primeiro()
    {
        var arquivos = ArquivoDoConflito.Ler("M  src/Resolvido.java\nUU src/Pedido.java\n?? nota.txt\nAA docs/nota.md\nUD apagado.txt\n");

        arquivos.Should().Equal(
            new ArquivoDoConflito("UU", "src/Pedido.java", true),
            new ArquivoDoConflito("AA", "docs/nota.md", true),
            new ArquivoDoConflito("UD", "apagado.txt", true),
            new ArquivoDoConflito("M ", "src/Resolvido.java", false),
            new ArquivoDoConflito("??", "nota.txt", false));
    }

    [Theory]
    [InlineData("UU", "alterado dos dois lados")]
    [InlineData("AA", "criado dos dois lados")]
    [InlineData("DU", "excluído de um lado, alterado do outro")]
    [InlineData("UA", "criado de um lado")]
    [InlineData("DD", "excluído dos dois lados")]
    [InlineData("M ", "sem conflito")]
    public void Situacao_usa_a_descricao_do_conflito(string codigo, string esperado)
    {
        ArquivoDoConflito.Ler($"{codigo} a.txt").Single().Situacao.Should().Be(esperado);
    }

    [Fact]
    public void Renomeado_mostra_o_caminho_novo()
    {
        ArquivoDoConflito.Ler("R  antigo/A.java -> novo/A.java").Single().Should().Be(new ArquivoDoConflito("R ", "novo/A.java", false));
    }

    [Fact]
    public void Desfaz_as_aspas_e_os_escapes_do_git()
    {
        var arquivos = ArquivoDoConflito.Ler("UU \"src/Pedido \\303\\251 \\\"novo\\\".java\"\r\nR  \"a -> b.txt\" -> \"pasta/a\\303\\247\\303\\243o.txt\"");

        arquivos.Select(a => a.Caminho).Should().Equal("src/Pedido é \"novo\".java", "pasta/ação.txt");
    }

    [Theory]
    [InlineData("")]
    [InlineData("## main...origin/main")]
    [InlineData("UU")]
    public void Ignora_linhas_sem_arquivo(string saida)
    {
        ArquivoDoConflito.Ler(saida).Should().BeEmpty();
    }
}
