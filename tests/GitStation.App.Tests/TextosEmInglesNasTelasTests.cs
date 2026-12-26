using System.Globalization;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Galeria;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Projetos;

namespace GitStation.App.Tests;

/// <summary>O que aparecia em português ou cortado com a interface em inglês: data do histórico, ficha do blame e dados de exemplo.</summary>
public sealed class TextosEmInglesNasTelasTests
{
    internal static T NoIdioma<T>(string codigo, Func<T> ler)
    {
        var anterior = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(codigo);
            return ler();
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }

    [Fact]
    public void Coluna_de_data_alarga_ate_caber_a_data_em_ingles_e_nao_encolhe_a_do_portugues()
    {
        WpfDeTeste.Executar(() =>
        {
            DataGridTextColumn Ajustada(string lingua)
            {
                var grade = new DataGrid { Language = XmlLanguage.GetLanguage(lingua), FontSize = 13, FontFamily = new FontFamily("Segoe UI") };
                var coluna = new DataGridTextColumn { Width = 132, MinWidth = 132 };
                grade.Columns.Add(coluna);
                LarguraDeData.Ajustar(grade, coluna, "g");
                return coluna;
            }

            var fonte = new Typeface(new FontFamily("Segoe UI"), default, default, default);
            var textoIngles = LarguraDeData.Medir("g", CultureInfo.GetCultureInfo("en-US"), fonte, 13, 1);
            var textoPortugues = LarguraDeData.Medir("g", CultureInfo.GetCultureInfo("pt-BR"), fonte, 13, 1);
            textoIngles.Should().BeGreaterThan(textoPortugues, "o \"PM\" e o mês primeiro deixam a data em inglês mais larga");

            var ingles = Ajustada("en-US");
            ingles.MinWidth.Should().BeGreaterThanOrEqualTo(textoIngles + LarguraDeData.Folga);
            ingles.Width.Value.Should().BeGreaterThanOrEqualTo(ingles.MinWidth, "a largura padrão (Restaurar colunas) também cabe a data");
            ingles.MinWidth.Should().BeGreaterThan(132, "132 px cortava \"12/28/2026 10:58 PM\"");

            var portugues = Ajustada("pt-BR");
            (portugues.Width.Value, portugues.MinWidth).Should().Be((132, 132), "no português a largura de antes já cabe");
        });
    }

    [Fact]
    public void Ficha_do_blame_conta_commits_e_blocos_no_idioma_da_interface()
    {
        NoIdioma("en", () => JanelaBlame.Juntar(JanelaBlame.Resumo("HEAD", 2), GitStation.Core.Plural.De(3, "Blocos")))
            .Should().Be("HEAD   •   2 commits   •   3 blocks");
        NoIdioma("en", () => JanelaBlame.Juntar(JanelaBlame.Resumo(new string('a', 40), 1), Localizacao.Textos.Ler("Carregando")))
            .Should().Be("aaaaaaaaa   •   1 commit   •   Loading…");
        NoIdioma("pt-BR", () => JanelaBlame.Juntar(JanelaBlame.Resumo("HEAD", 1), GitStation.Core.Plural.De(1, "Blocos")))
            .Should().Be("HEAD   •   1 commit   •   1 bloco");
    }

    [Fact]
    public void Dados_de_exemplo_usam_os_textos_do_leitor_no_idioma_da_interface()
    {
        var situacoes = NoIdioma("en", () =>
        {
            var projetos = new ConfiguracaoDeExemplo().Projetos;
            return new LeitorDeExemplo().LerTodosAsync(projetos).GetAwaiter().GetResult();
        });

        var textos = situacoes.SelectMany(s => NoIdioma("en", () => ApresentacaoDoEstado.Situacao(s.Estado))).Select(e => e.Texto).ToList();
        textos.Should().Contain(["rebase in progress", "folder not found"]).And.NotContain(t => t.Contains("andamento") || t.Contains("pasta"));
        NoIdioma("en", () => OperacoesEmAndamento.Tipo(situacoes.Single(s => s.Projeto.Nome == "framework-util").Estado.Operacao))
            .Should().Be(TipoEmAndamento.Rebase, "a etiqueta da grade reconhece a operação e a mostra traduzida");
    }
}
