using GitStation.Core.Atualizacao;

namespace GitStation.Tests;

public sealed class HistoricoDeVersoesTests
{
    [Fact]
    public void Recurso_incorporado_tem_releases_publicadas_com_notas_e_sem_duplicatas()
    {
        var versoes = HistoricoDeVersoes.Incorporado;

        versoes.Should().Contain(v => v.Versao == "0.2.20" && v.Data == new DateOnly(2026, 12, 2));
        versoes.Should().Contain(v => v.Versao == "0.1.1");
        versoes.Should().OnlyHaveUniqueItems(v => v.Versao);
        versoes.Should().OnlyContain(v => v.Data != null && v.Secoes.Count > 0);
    }

    [Fact]
    public void Leitura_separa_as_versoes_e_ignora_o_que_ainda_esta_em_desenvolvimento()
    {
        using var leitor = new StringReader("""
            ## Em desenvolvimento
            ### Adicionado
            - Item que ainda não saiu.

            ## 1.2.0 - 2026-11-02
            ### Adicionado
            - Histórico offline.
            ### Corrigido
            - Carregamento das notas.

            ## 1.1.0 - 2026-10-15
            ### Melhorado
            - Grade de projetos.
            """);

        var versoes = HistoricoDeVersoes.Ler(leitor);

        versoes.Select(v => v.Versao).Should().Equal("1.2.0", "1.1.0");
        versoes[0].Secoes.Select(s => s.Titulo).Should().Equal("Adicionado", "Corrigido");
        versoes[0].Secoes[1].Itens.Should().Equal("Carregamento das notas.");
        versoes[1].Secoes.Should().ContainSingle().Which.Itens.Should().Equal("Grade de projetos.");
    }

    [Fact]
    public void Notas_do_feed_aceitam_o_trecho_do_changelog_e_notas_sem_data()
    {
        var publicada = HistoricoDeVersoes.DoFeed("1.2.0", "## 1.2.0 - 2026-12-02\r\n\r\n### Corrigido\r\n- Ajuste no editor.");
        var antiga = HistoricoDeVersoes.DoFeed("1.1.0", "- Primeira nota.\n- Segunda nota.");

        publicada.Data.Should().Be(new DateOnly(2026, 12, 2));
        publicada.Secoes.Should().ContainSingle().Which.Itens.Should().Equal("Ajuste no editor.");
        antiga.Data.Should().BeNull();
        antiga.Secoes.Should().ContainSingle().Which.Itens.Should().Equal("Primeira nota.", "Segunda nota.");
    }

    [Fact]
    public void Exibe_negrito_antigo_como_texto_e_preserva_os_asteriscos_de_codigo()
    {
        const string markdown = "### **Corrigido**\n- **Primeiro ajuste** e **segundo ajuste** em `src/**/Arquivo.cs`.\n- Texto com ** isolado.";
        var notas = HistoricoDeVersoes.DoFeed("1.2.0", markdown);

        var secao = notas.Secoes.Should().ContainSingle().Subject;
        secao.Titulo.Should().Be("Corrigido");
        secao.Itens.Should().Equal("Primeiro ajuste e segundo ajuste em `src/**/Arquivo.cs`.", "Texto com ** isolado.");
        HistoricoDeVersoes.Incorporado.SelectMany(v => v.Secoes.SelectMany(s => s.Itens))
            .Should().NotContain(s => s.StartsWith("**", StringComparison.Ordinal));
    }
}
