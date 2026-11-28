using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Messaging;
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
            "GitHub Claro", "GitHub Escuro", "Solarized Claro", "Solarized Escuro", "Monokai"]);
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
            foreach (var cor in new[] { s.Comentario, s.PalavraChave, s.Texto, s.Numero, s.Tipo, s.Anotacao, s.Delimitador })
                Contraste.Razao(Ler(cor), Ler(p.Fundo)).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, $"{app.Id}: {cor} sobre {p.Fundo}");
        }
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
