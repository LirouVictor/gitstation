using System.Windows.Media;
using GitStation.App.Tema;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Tests;

public class CatalogoDeTemasTests
{
    readonly CatalogoDeTemas _catalogo = new();

    [Theory]
    [InlineData("mono-claro")]
    [InlineData("mono-escuro")]
    public void Monocromatico_tem_destaque_neutro_e_diff_com_estados_coloridos(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        var destaque = tema[PapelDeCor.Destaque];
        destaque.R.Should().Be(destaque.G);
        destaque.G.Should().Be(destaque.B);
        var editor = TemasDoEditor.Buscar(null).Paleta(tema);
        editor.Fundo.Should().Be(MontadorDoTemaMonaco.Hex(tema[PapelDeCor.Painel]));
        editor.Sintaxe.PalavraChave.Should().NotBe(editor.Texto);
        editor.Inserido.Should().NotBe(editor.Removido).And.NotBe(editor.Modificado);
    }

    [Fact]
    public void Claro_padrao_preserva_painel_botoes_e_selecao_originais()
    {
        var tema = _catalogo.Buscar(CatalogoDeTemas.IdClaro)!;
        tema[PapelDeCor.Painel].Should().Be(Color.FromRgb(0xFD, 0xFD, 0xFE));
        tema[PapelDeCor.BotaoSutil].Should().Be(Color.FromRgb(0xE4, 0xE9, 0xF0));
        tema[PapelDeCor.GradeSel].Should().Be(Color.FromRgb(0xD9, 0xE6, 0xFB));
    }

    [Fact]
    public void Solarized_escuro_usa_azul_petroleo_e_alterna_para_o_creme()
    {
        var tema = _catalogo.Buscar("solarized-escuro")!;
        var familia = Modulos.Personalizacao.FamiliaDeTema.De(tema);
        familia.Nome.Should().Be("GitStation Solarized");
        familia.IdClaro.Should().Be("solarized-claro");
        tema[PapelDeCor.Fundo].Should().Be(Color.FromRgb(0x00, 0x2B, 0x36));
        Contraste(tema[PapelDeCor.TextoFraco], tema[PapelDeCor.GradeSel]).Should().BeGreaterThanOrEqualTo(4.5);
        Contraste(tema[PapelDeCor.TextoFracoLateral], tema[PapelDeCor.SelNaLateral]).Should().BeGreaterThanOrEqualTo(4.5);
        TemasDoEditor.Buscar(null).Paleta(tema).Fundo.Should().Be(MontadorDoTemaMonaco.Hex(tema[PapelDeCor.Painel]));
    }

    [Fact]
    public void Solarized_claro_usa_fundo_quente_no_app_e_no_editor()
    {
        var tema = _catalogo.Buscar("solarized-claro")!;
        foreach (var papel in new[] { PapelDeCor.Painel, PapelDeCor.BotaoSutil, PapelDeCor.BotaoHover, PapelDeCor.GradeHover, PapelDeCor.GradeSel })
            tema[papel].R.Should().BeGreaterThan(tema[papel].B, $"{papel} deve acompanhar o fundo creme");
        var painel = tema[PapelDeCor.Painel];
        var selecao = tema[PapelDeCor.GradeSel];
        Contraste(selecao, painel).Should().BeGreaterThan(Contraste(tema[PapelDeCor.GradeHover], painel));
        Contraste(tema[PapelDeCor.TextoFraco], selecao).Should().BeGreaterThanOrEqualTo(4.5);
        TemasDoEditor.Buscar(null).Paleta(tema).Fundo.Should().Be(MontadorDoTemaMonaco.Hex(tema[PapelDeCor.Painel]));
    }

    [Fact]
    public void Solarized_claro_mantem_a_lateral_azul_marinho_com_texto_quente()
    {
        var tema = _catalogo.Buscar("solarized-claro")!;
        var fundo = tema[PapelDeCor.FundoLateral];
        var texto = tema[PapelDeCor.TextoLateral];
        fundo.B.Should().BeGreaterThan(fundo.R);
        texto.R.Should().BeGreaterThan(texto.B);
        Contraste(tema[PapelDeCor.TextoFracoLateral], tema[PapelDeCor.SelNaLateral]).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [InlineData(CatalogoDeTemas.IdCafeEscuro)]
    [InlineData(CatalogoDeTemas.IdCafeClaro)]
    public void Cafe_e_uma_familia_a_parte_com_superficies_quentes(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        _catalogo.Todos.Where(t => t.Escuro).Select(Modulos.Personalizacao.FamiliaDeTema.De).Should().ContainSingle(f => f.Nome == "Café")
            .Which.Should().Be(new Modulos.Personalizacao.FamiliaDeTema(CatalogoDeTemas.IdCafeEscuro, CatalogoDeTemas.IdCafeClaro, "Café"));
        foreach (var papel in new[] { PapelDeCor.Fundo, PapelDeCor.Painel, PapelDeCor.BotaoSutil, PapelDeCor.GradeSel, PapelDeCor.FundoLateral })
            tema[papel].R.Should().BeGreaterThan(tema[papel].B, $"{id}: {papel}");
        Contraste(tema[PapelDeCor.TextoFraco], tema[PapelDeCor.GradeSel]).Should().BeGreaterThanOrEqualTo(4.5);
        Contraste(tema[PapelDeCor.TextoFracoLateral], tema[PapelDeCor.SelNaLateral]).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void Monocromatico_claro_tem_superficies_cinzas()
    {
        var tema = _catalogo.Buscar("mono-claro")!;
        foreach (var papel in new[] { PapelDeCor.Fundo, PapelDeCor.Painel, PapelDeCor.PainelClaro })
        {
            var cor = tema[papel];
            Math.Abs(cor.R - cor.G).Should().BeLessThanOrEqualTo(1);
            Math.Abs(cor.G - cor.B).Should().BeLessThanOrEqualTo(1);
        }
    }

    public static TheoryData<string> Ids()
    {
        var dados = new TheoryData<string>();
        foreach (var tema in new CatalogoDeTemas().Todos) dados.Add(tema.Id);
        return dados;
    }

    [Fact]
    public void Tem_18_temas_em_9_pares()
    {
        _catalogo.Todos.Should().HaveCount(18);
        _catalogo.Todos.Count(t => t.Escuro).Should().Be(9);
        foreach (var tema in _catalogo.Todos)
        {
            var par = _catalogo.ParDe(tema);
            par.Escuro.Should().Be(!tema.Escuro);
            par.Par.Should().Be(tema.Id);
        }
    }

    [Fact]
    public void Familia_do_par_do_programa_se_chama_GitStation_e_nao_Escuro()
    {
        var familias = _catalogo.Todos.Where(t => t.Escuro).Select(Modulos.Personalizacao.FamiliaDeTema.De).ToList();
        var programa = familias.Single(f => f.IdEscuro == CatalogoDeTemas.IdEscuro);
        programa.Nome.Should().Be("GitStation");
        programa.IdClaro.Should().Be(CatalogoDeTemas.IdClaro);
        familias.Select(f => f.Nome).Should().OnlyHaveUniqueItems().And.NotContain(n => n.Contains("scuro", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("azul-claro", 0x00, 0x46, 0xAF)]
    [InlineData("esmeralda-claro", 0x00, 0x80, 0x7C)]
    [InlineData("ameixa-claro", 0x73, 0x3B, 0xB5)]
    [InlineData("grafite-claro", 0xEA, 0x47, 0x10)]
    [InlineData("amarelo-claro", 0xB8, 0x84, 0x00)]
    public void Familia_clara_usa_a_cor_do_logo_e_tem_lateral_escura_tingida(string id, byte r, byte g, byte b)
    {
        var tema = _catalogo.Buscar(id)!;
        tema[PapelDeCor.Destaque].Should().Be(Color.FromRgb(r, g, b));
        DerivacaoDePaleta.LateralEscura(tema.Cores).Should().BeTrue($"{id}: lateral escura como no Claro do programa");
        tema[PapelDeCor.FundoLateral].Should().NotBe(_catalogo.Buscar(CatalogoDeTemas.IdClaro)![PapelDeCor.FundoLateral]);
    }

    [Fact]
    public void Grafite_virou_Laranja_sem_mudar_o_id()
    {
        _catalogo.Buscar("grafite-escuro")!.Nome.Should().Be("Laranja escuro");
        _catalogo.Buscar("grafite-claro")!.Nome.Should().Be("Laranja claro");
    }

    [Theory]
    [InlineData("verde-amarelo-escuro", "amarelo-escuro")]
    [InlineData("verde-amarelo-claro", "amarelo-claro")]
    public void Id_do_Nacional_removido_abre_o_Amarelo_do_mesmo_lado(string antigo, string novo)
    {
        _catalogo.Todos.Should().NotContain(t => t.Id == antigo);
        _catalogo.Buscar(antigo)!.Id.Should().Be(novo);
        _catalogo.BuscarOuPadrao(antigo).Id.Should().Be(novo);
    }

    [Fact]
    public void Privado_com_par_no_Nacional_alterna_para_o_Amarelo()
    {
        _catalogo.DefinirPrivados([Privado("empresa", "verde-amarelo-claro"), Privado("verde-amarelo-escuro", "claro")])
            .Should().BeEquivalentTo("verde-amarelo-escuro");
        _catalogo.ParDe(_catalogo.Buscar("empresa")!).Id.Should().Be("amarelo-claro");
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Cada_tema_tem_todas_as_cores_sem_repetir(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        tema.Cores.Should().HaveCount(Enum.GetValues<PapelDeCor>().Length);
        SemTextoSobreDestaque(tema).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Saida_e_preta_em_qualquer_tema(string id) =>
        _catalogo.Buscar(id)![PapelDeCor.Console].Should().Be(Colors.Black);

    [Theory]
    [MemberData(nameof(Ids))]
    public void Tema_claro_nao_usa_branco_puro(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        if (!tema.Escuro) SemTextoSobreDestaque(tema).Should().NotContain(Colors.White);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Texto_tem_contraste_com_o_fundo(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        Contraste(tema[PapelDeCor.Texto], tema[PapelDeCor.Fundo]).Should().BeGreaterThan(7);
        Contraste(tema[PapelDeCor.Texto], tema[PapelDeCor.Painel]).Should().BeGreaterThan(7);
        Contraste(tema[PapelDeCor.TextoFraco], tema[PapelDeCor.Painel]).Should().BeGreaterThan(3);
    }

    [Fact]
    public void Tema_inexistente_cai_no_escuro() =>
        _catalogo.BuscarOuPadrao("privado-sem-acesso").Id.Should().Be(CatalogoDeTemas.IdEscuro);

    [Fact]
    public void Privado_valido_entra_no_catalogo_derivado_da_base()
    {
        var rejeitados = _catalogo.DefinirPrivados([Privado("empresa-escuro", "empresa-claro"), Privado("empresa-claro", "empresa-escuro", escuro: false)]);

        rejeitados.Should().BeEmpty();
        var tema = _catalogo.Buscar("empresa-escuro")!;
        tema.Privado.Should().BeTrue();
        tema[PapelDeCor.Console].Should().Be(Colors.Black);
        tema[PapelDeCor.Destaque].Should().Be(Color.FromRgb(0x11, 0x22, 0x33));
        _catalogo.ParDe(tema).Id.Should().Be("empresa-claro");
    }

    [Fact]
    public void Privado_invalido_ou_com_id_do_programa_fica_de_fora()
    {
        var rejeitados = _catalogo.DefinirPrivados([Privado("escuro", "claro"), Privado("ruim", "claro") with { Destaque = "azul" }]);

        rejeitados.Should().BeEquivalentTo("escuro", "ruim");
        _catalogo.Todos.Should().HaveCount(18);
    }

    [Fact]
    public void Privado_sem_par_valido_alterna_para_o_tema_base()
    {
        _catalogo.DefinirPrivados([Privado("solto", "nao-existe")]);
        _catalogo.ParDe(_catalogo.Buscar("solto")!).Id.Should().Be(CatalogoDeTemas.IdClaro);
    }

    // O texto sobre o destaque é branco em quase todos e fica fora das regras de cor única e de claro sem branco.
    static IEnumerable<Color> SemTextoSobreDestaque(DefinicaoDeTema tema) => tema.Cores.Where((_, i) => i != (int)PapelDeCor.TextoSobreDestaque);

    static TemaPrivado Privado(string id, string par, bool escuro = true) =>
        new(id, "Privado " + id, par, escuro, "#101820", "#112233", "#223344", "#334455");

    static double Contraste(Color a, Color b)
    {
        var (claro, escuro) = (Math.Max(Luz(a), Luz(b)), Math.Min(Luz(a), Luz(b)));
        return (claro + 0.05) / (escuro + 0.05);
    }

    static double Luz(Color c) => (0.2126 * Canal(c.R)) + (0.7152 * Canal(c.G)) + (0.0722 * Canal(c.B));

    static double Canal(byte v)
    {
        var s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
