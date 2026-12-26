using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Tests;

public sealed partial class TemasDoEditorTests : IDisposable
{
    readonly string _pasta = Path.Combine(Path.GetTempPath(), "mge" + Guid.NewGuid().ToString("N")[..6]);
    readonly CatalogoDeTemas _catalogo = new();

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    public static TheoryData<string> Ids()
    {
        var dados = new TheoryData<string>();
        foreach (var tema in TemasDoEditor.Todos) dados.Add(tema.Id);
        return dados;
    }

    [GeneratedRegex("^#[0-9A-F]{6}([0-9A-F]{2})?$")]
    private static partial Regex CorMonaco();

    [GeneratedRegex("^[0-9A-F]{6}$")]
    private static partial Regex CorDeRegra();

    [Fact]
    public void Padrao_e_o_GitStation()
    {
        new PreferenciasDeAparencia().TemaDoEditor.Should().BeNull();
        TemasDoEditor.Buscar(null).Id.Should().Be(TemasDoEditor.IdPadrao);
        TemasDoEditor.Buscar("tema-que-saiu").Id.Should().Be(TemasDoEditor.IdPadrao);
        TemasDoEditor.Todos.Select(t => t.Id).Should().OnlyHaveUniqueItems();
        TemasDoEditor.Todos.Select(t => t.Nome).Should().Contain(["Dracula", "Catppuccin Latte", "Catppuccin Mocha", "One Dark",
            "Monokai", .. new[] { "TemaEditorGitHubClaro", "TemaEditorGitHubEscuro", "TemaEditorSolarizedClaro", "TemaEditorSolarizedEscuro",
                "TemaCafeClaro", "TemaCafeEscuro" }.Select(chave => Textos.Ler(chave))]);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Cada_tema_define_as_cores_minimas_e_a_sintaxe(string id)
    {
        foreach (var app in new[] { CatalogoDeTemas.IdClaro, CatalogoDeTemas.IdEscuro })
        {
            var tema = MontadorDoTemaMonaco.Montar(TemasDoEditor.Buscar(id).Paleta(_catalogo.Buscar(app)!));
            tema.Cores.Keys.Should().Contain(MontadorDoTemaMonaco.CoresMinimas);
            tema.Cores.Values.Should().OnlyContain(c => CorMonaco().IsMatch(c), $"{id}: cor em #RRGGBB ou #RRGGBBAA");
            tema.Css.Values.Should().OnlyContain(c => CorMonaco().IsMatch(c));
            tema.Regras.Select(r => r.Token).Should().Contain(["comment", "keyword", "string", "number", "type"]);
            tema.Regras.Should().OnlyContain(r => CorDeRegra().IsMatch(r.Foreground), $"{id}: regra sem # e com 6 dígitos");
            tema.Base.Should().BeOneOf("vs", "vs-dark");
        }
    }

    [Fact]
    public void Tema_fixo_nao_muda_com_o_app_e_o_GitStation_muda()
    {
        var (claro, escuro) = (_catalogo.Buscar(CatalogoDeTemas.IdClaro)!, _catalogo.Buscar(CatalogoDeTemas.IdEscuro)!);
        foreach (var tema in TemasDoEditor.Todos.Where(t => !t.SegueOApp))
            tema.Paleta(claro).Should().Be(tema.Paleta(escuro), tema.Id);

        var gitstation = TemasDoEditor.Buscar(TemasDoEditor.IdPadrao);
        gitstation.SegueOApp.Should().BeTrue();
        MontadorDoTemaMonaco.Montar(gitstation.Paleta(claro)).Base.Should().Be("vs");
        MontadorDoTemaMonaco.Montar(gitstation.Paleta(escuro)).Base.Should().Be("vs-dark");
        gitstation.Paleta(escuro).Fundo.Should().Be(MontadorDoTemaMonaco.Hex(escuro[PapelDeCor.Painel]));
        gitstation.Paleta(escuro).Inserido.Should().Be("#02B7B3", "inserções no verde-água do logo");
    }

    [Fact]
    public void Sintaxe_do_GitStation_se_le_sobre_o_painel_de_todas_as_familias()
    {
        foreach (var app in _catalogo.Todos)
        {
            var p = TemasDoEditor.Buscar(TemasDoEditor.IdPadrao).Paleta(app);
            var s = p.Sintaxe;
            string[] cores = [s.Comentario, s.PalavraChave, s.Texto, s.Numero, s.Tipo, s.Anotacao, s.Atributo, s.Delimitador, s.Funcao!, s.Constante!, s.Chave!, .. s.Colchetes!];
            foreach (var cor in cores)
                Contraste.Razao(Ler(cor), Ler(p.Fundo)).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, $"{app.Id}: {cor} sobre {p.Fundo}");
            Contraste.Razao(Ler(s.Comentario), Ler(p.Fundo)).Should().BeLessThanOrEqualTo(Contraste.Razao(app[PapelDeCor.TextoFraco], Ler(p.Fundo)),
                $"{app.Id}: comentário mais apagado que o texto fraco");
        }
    }

    [Fact]
    public void GitStation_separa_metodo_constante_chave_e_pinta_os_colchetes_nas_cores_do_logo()
    {
        foreach (var app in new[] { CatalogoDeTemas.IdClaro, CatalogoDeTemas.IdEscuro })
        {
            var tema = MontadorDoTemaMonaco.Montar(TemasDoEditor.Buscar(TemasDoEditor.IdPadrao).Paleta(_catalogo.Buscar(app)!));
            string Cor(string token) => tema.Regras.Last(r => r.Token == token).Foreground;
            new[] { Cor("keyword"), Cor("type.identifier"), Cor("function"), Cor("constant"), Cor("number"), Cor("string"), Cor("annotation") }
                .Should().OnlyHaveUniqueItems(app);
            tema.Regras.Single(r => r.Token == "comment").FontStyle.Should().Be("italic");
            Cor("string.key.json").Should().NotBe(Cor("string.value.json"), "chave e valor do JSON se distinguem");
            Enumerable.Range(1, 5).Select(i => tema.Cores[$"editorBracketHighlight.foreground{i}"]).Should().OnlyHaveUniqueItems();
            tema.Cores.Should().ContainKeys("editor.wordHighlightBackground", "editor.selectionHighlightBackground", "diffEditor.border");
        }
    }

    [Fact]
    public void Xml_e_html_sobrescrevem_as_cores_especificas_do_tema_base()
    {
        foreach (var app in new[] { CatalogoDeTemas.IdClaro, CatalogoDeTemas.IdEscuro })
        {
            var paleta = TemasDoEditor.Buscar(TemasDoEditor.IdPadrao).Paleta(_catalogo.Buscar(app)!);
            var regras = MontadorDoTemaMonaco.Montar(paleta).Regras.ToDictionary(r => r.Token, r => r.Foreground);
            foreach (var linguagem in new[] { "xml", "html" })
            {
                regras[$"delimiter.{linguagem}"].Should().Be(regras["delimiter"]);
                regras[$"attribute.value.{linguagem}"].Should().Be(regras["string"]);
                regras[$"metatag.{linguagem}"].Should().Be(regras["tag"]);
            }
            regras["metatag.content.html"].Should().Be(regras["attribute.name"]);
        }
    }

    [Fact]
    public void Tokens_especificos_usam_a_paleta_escolhida_e_preservam_o_Java()
    {
        foreach (var tema in TemasDoEditor.Todos)
        {
            var paleta = tema.Paleta(_catalogo.Buscar(CatalogoDeTemas.IdClaro)!);
            var regras = MontadorDoTemaMonaco.Montar(paleta).Regras.ToDictionary(r => r.Token, r => r.Foreground);
            regras["attribute.value.hex.css"].Should().Be(regras["number"]);
            regras["attribute.value.unit.less"].Should().Be(regras["number"]);
            regras["keyword.flow.scss"].Should().Be(regras["keyword"]);
            regras["operator.swift"].Should().Be(regras["delimiter"]);
            regras["string.sql"].Should().Be(regras["string"]);
            regras["string.yaml"].Should().Be(regras["string"]);
            regras["number.hex.js"].Should().Be(regras["number"]);
            regras["variable.predefined.shell"].Should().Be(regras["variable"]);
            regras.Should().NotContainKeys("number.hex", "number.hex.java");
        }
    }

    [Fact]
    public void Tema_fixo_sem_cores_novas_herda_as_proximas()
    {
        var dracula = MontadorDoTemaMonaco.Montar(TemasDoEditor.Buscar("dracula").Paleta(_catalogo.Buscar(CatalogoDeTemas.IdEscuro)!));
        dracula.Regras.Last(r => r.Token == "function").Foreground.Should().Be("50FA7B", "método cai na cor da anotação");
        dracula.Regras.Last(r => r.Token == "constant").Foreground.Should().Be("BD93F9", "constante cai na cor do número");
        dracula.Cores.Keys.Should().NotContain(k => k.StartsWith("editorBracketHighlight", StringComparison.Ordinal), "vale o padrão do Monaco");
    }

    [Theory]
    [InlineData("cafe-escuro", CatalogoDeTemas.IdCafeEscuro)]
    [InlineData("cafe-claro", CatalogoDeTemas.IdCafeClaro)]
    public void Cafe_do_editor_e_independente_do_tema_do_app_e_se_le_tambem_nas_linhas_alteradas(string id, string app)
    {
        var tema = TemasDoEditor.Buscar(id);
        tema.SegueOApp.Should().BeFalse("o editor tem escolha própria");
        var p = tema.Paleta(_catalogo.Buscar(CatalogoDeTemas.IdEscuro)!);
        p.Fundo.Should().Be(MontadorDoTemaMonaco.Hex(_catalogo.Buscar(app)![PapelDeCor.Painel]), "combina quando os dois são Café");

        var s = p.Sintaxe;
        string[] cores = [p.Numeros, s.Comentario, s.PalavraChave, s.Texto, s.Numero, s.Tipo, s.Anotacao, s.Delimitador, s.Funcao!, s.Constante!, s.Chave!, .. s.Colchetes!];

        // Linha inteira nova ou removida: a faixa do trecho entra por cima da faixa da linha. As do conflito seguem o style.css.
        static Color Sobre(Color fundo, string cor, double alfa) => DerivacaoDePaleta.Mistura(fundo, Ler(cor), alfa);
        var fundo = Ler(p.Fundo);
        Color LinhaInteira(string cor) => Sobre(Sobre(fundo, cor, p.Faixas.Linha / 255d), cor, p.Faixas.Trecho / 255d);
        var css = MontadorDoTemaMonaco.Montar(p).Css;
        var alterada = Sobre(fundo, css["--alteracao"], 0.20);
        var fundos = new Dictionary<string, Color>
        {
            ["fundo"] = fundo, ["nova"] = LinhaInteira(p.Inserido), ["removida"] = LinhaInteira(p.Removido),
            ["conflito"] = Sobre(fundo, css["--conflito"], 0.27), ["adição"] = Sobre(fundo, css["--adicao"], 0.25),
            ["exclusão"] = Sobre(fundo, css["--exclusao"], 0.25), ["alterada"] = alterada, ["palavra"] = Sobre(alterada, css["--alteracao"], 0.38),
        };
        foreach (var cor in cores)
            foreach (var (nome, atras) in fundos)
                Contraste.Razao(Ler(cor), atras).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, $"{id}: {cor} sobre {nome}");
    }

    [Fact]
    public void Escolha_persiste_e_avisa_o_editor()
    {
        var pasta = new PastaDeDados(_pasta);
        IArmazenamento<PreferenciasDeAparencia> Arquivo() => new Armazenamento<PreferenciasDeAparencia>(pasta, "aparencia", padrao: () => new PreferenciasDeAparencia());
        var preferencias = new ServicoDePreferencias(Arquivo());
        var mensageiro = new WeakReferenceMessenger();
        var tema = new ServicoDeTema(_catalogo, new Armazenamento<PreferenciasDeTema>(pasta, "tema", padrao: () => new PreferenciasDeTema("escuro")),
            new AplicadorQueNaoFazNada(), mensageiro);
        tema.Iniciar();
        var editor = new ServicoDoTemaDoEditor(preferencias, tema, mensageiro);
        var avisos = 0;
        editor.Mudou += () => avisos++;

        editor.Escolhido.Id.Should().Be(TemasDoEditor.IdPadrao);
        tema.Trocar(CatalogoDeTemas.IdClaro);
        avisos.Should().Be(1, "o GitStation segue o tema do app");

        preferencias.Alterar(p => p with { TemaDoEditor = "dracula" });
        avisos.Should().Be(2);
        tema.Trocar(CatalogoDeTemas.IdEscuro);
        avisos.Should().Be(2, "tema fixo não muda com o app");
        editor.Atual().Cores["editor.background"].Should().Be("#282A36");

        new ServicoDePreferencias(Arquivo()).Valor.TemaDoEditor.Should().Be("dracula");
    }

    static Color Ler(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    sealed class AplicadorQueNaoFazNada : IAplicadorDeTema
    {
        public void Aplicar(DefinicaoDeTema tema, bool animar)
        {
        }
    }
}
