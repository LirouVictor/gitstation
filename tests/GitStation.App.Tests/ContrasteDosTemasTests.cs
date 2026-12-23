using System.Windows.Media;
using GitStation.App.Tema;

namespace GitStation.App.Tests;

/// <summary>Contraste (WCAG) dos pares texto/fundo mais usados em todos os temas do catálogo.</summary>
public class ContrasteDosTemasTests
{
    readonly CatalogoDeTemas _catalogo = new();

    public static TheoryData<string> Ids()
    {
        var dados = new TheoryData<string>();
        foreach (var tema in new CatalogoDeTemas().Todos) dados.Add(tema.Id);
        return dados;
    }

    [Fact]
    public void Razao_conhecida_preto_no_branco_e_21()
    {
        Contraste.Razao(Colors.Black, Colors.White).Should().BeApproximately(21, 0.01);
        Contraste.Razao(Colors.Gray, Colors.Gray).Should().BeApproximately(1, 0.001);
    }

    public static IEnumerable<object[]> TextosNormais() =>
        from id in new CatalogoDeTemas().Todos.Select(t => t.Id)
        from par in new[]
        {
            (PapelDeCor.Texto, PapelDeCor.Fundo), (PapelDeCor.Texto, PapelDeCor.Painel), (PapelDeCor.TextoForte, PapelDeCor.Painel),
            (PapelDeCor.TextoFraco, PapelDeCor.Painel), (PapelDeCor.Texto, PapelDeCor.Lateral), (PapelDeCor.Texto, PapelDeCor.Cartao2),
            (PapelDeCor.Texto, PapelDeCor.GradeSel), (PapelDeCor.ConsoleTexto, PapelDeCor.Console),
            (PapelDeCor.TextoLateral, PapelDeCor.FundoLateral), (PapelDeCor.TextoLateral, PapelDeCor.PainelLateral),
            (PapelDeCor.TextoFracoLateral, PapelDeCor.PainelLateral), (PapelDeCor.TextoLateral, PapelDeCor.SelNaLateral),
        }
        select new object[] { id, par.Item1, par.Item2 };

    [Theory]
    [MemberData(nameof(TextosNormais))]
    public void Texto_normal_tem_pelo_menos_4_5(string id, PapelDeCor texto, PapelDeCor fundo)
    {
        var tema = _catalogo.Buscar(id)!;
        Contraste.Razao(tema[texto], tema[fundo]).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, $"{id}: {texto} sobre {fundo}");
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Cores_do_console_tem_contraste_sobre_o_preto(string id)
    {
        WpfDeTeste.Executar(() =>
        {
            var tema = _catalogo.Buscar(id)!;
            var recursos = DicionarioDoTema.Montar(tema);
            var cabecalho = (SolidColorBrush)recursos["Grade.FundoDoCabecalho"];
            Contraste.Razao(tema[PapelDeCor.TextoForte], cabecalho.Color).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal);
            foreach (var papel in new[] { "TextoFraco", "Comando", "Titulo", "Ok", "Aviso", "Erro" })
            {
                var pincel = (SolidColorBrush)recursos[$"Tema.Console{papel}"];
                Contraste.Razao(pincel.Color, tema[PapelDeCor.Console]).Should().BeGreaterThanOrEqualTo(7);
            }
        });
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Contador_da_lateral_se_le_no_Cafe_e_segue_o_destaque_nos_demais(string id) => WpfDeTeste.Executar(() =>
    {
        var tema = _catalogo.Buscar(id)!;
        var cor = ((SolidColorBrush)DicionarioDoTema.Montar(tema)["Tema.ContadorDaLateral"]).Color;
        if (id is CatalogoDeTemas.IdCafeEscuro or CatalogoDeTemas.IdCafeClaro)
            Contraste.Razao(cor, tema[PapelDeCor.PainelLateral]).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, id);
        else cor.Should().Be(tema[PapelDeCor.Destaque], id);
    });

    [Theory]
    [MemberData(nameof(Ids))]
    public void Destaque_e_cores_de_estado_se_leem_sobre_o_painel(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        foreach (var papel in new[] { PapelDeCor.Destaque, PapelDeCor.Verde, PapelDeCor.Amarelo, PapelDeCor.Laranja, PapelDeCor.Vermelho, PapelDeCor.Azul })
            Contraste.Razao(tema[papel], tema[PapelDeCor.Painel]).Should().BeGreaterThanOrEqualTo(Contraste.TextoGrandeOuControle, $"{id}: {papel} sobre o painel");
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Azul_e_roxo_do_logo_se_veem_no_centro_e_na_lateral(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        foreach (var (cor, fundo) in new[]
                 {
                     (PapelDeCor.MarcaAzul, PapelDeCor.Fundo), (PapelDeCor.MarcaRoxo, PapelDeCor.Fundo),
                     (PapelDeCor.MarcaAzulLateral, PapelDeCor.FundoLateral), (PapelDeCor.MarcaRoxoLateral, PapelDeCor.FundoLateral),
                 })
            Contraste.Razao(tema[cor], tema[fundo]).Should().BeGreaterThanOrEqualTo(Contraste.TextoGrandeOuControle, $"{id}: {cor} sobre {fundo}");
    }
}
