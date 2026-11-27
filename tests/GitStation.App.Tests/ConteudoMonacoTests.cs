using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class ConteudoMonacoTests
{
    [Fact]
    public void Envia_texto_inteiro_sem_as_linhas_artificiais_da_vista()
    {
        var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("a\r\nb"), ArquivoTexto.DeTexto("a\nB\n"));
        var dados = ConteudoMonaco.De("src/ação.cs", modelo, 12, true);
        dados.Antes.Should().Be("a\r\nb");
        dados.Depois.Should().Be("a\nB\n");
        dados.Caminho.Should().Be("src/ação.cs");
        dados.Mensagem.Should().BeNull();
    }

    [Fact]
    public void Binario_encaminha_para_a_visualizacao_padrao()
    {
        var dados = ConteudoMonaco.De("imagem.png", ModeloDiff.SemConteudo(SemTexto.Imagem), 1, false);
        dados.Mensagem.Should().Contain("visualização padrão");
        dados.Depois.Should().BeEmpty();
    }
}
