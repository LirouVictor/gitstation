using System.Windows.Media;
using GitStation.App.Modulos.Personalizacao;
using GitStation.App.Tema;

namespace GitStation.App.Tests;

/// <summary>Texto sobre o destaque (botão primário, pílula marcada, interruptor ligado): branco, e escuro no Amarelo.</summary>
public class TextoSobreDestaqueTests
{
    readonly CatalogoDeTemas _catalogo = new();

    public static TheoryData<string> Ids()
    {
        var dados = new TheoryData<string>();
        foreach (var tema in new CatalogoDeTemas().Todos) dados.Add(tema.Id);
        return dados;
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Texto_sobre_o_destaque_se_le_em_todo_tema(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        var texto = tema[PapelDeCor.TextoSobreDestaque];
        Contraste.Razao(texto, tema[PapelDeCor.Destaque]).Should().BeGreaterThanOrEqualTo(Contraste.TextoGrandeOuControle, id);

        // Onde o texto deixa de ser branco, ele é escolhido para o texto normal: o mínimo é o de texto.
        if (texto != Colors.White)
            foreach (var fundo in new[] { PapelDeCor.Destaque, PapelDeCor.DestaqueHover })
                Contraste.Razao(texto, tema[fundo]).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal, $"{id}: texto sobre {fundo}");
    }

    [Theory]
    [InlineData("amarelo-escuro")]
    [InlineData("amarelo-claro")]
    public void Amarelo_tem_texto_escuro_sobre_o_destaque(string id)
    {
        var tema = _catalogo.Buscar(id)!;
        Contraste.Luminancia(tema[PapelDeCor.TextoSobreDestaque]).Should().BeLessThan(0.05);
        Contraste.Razao(tema[PapelDeCor.TextoSobreDestaque], tema[PapelDeCor.Destaque]).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Fora_do_Amarelo_o_texto_continua_branco(string id)
    {
        if (id.StartsWith("amarelo", StringComparison.Ordinal)) return;
        _catalogo.Buscar(id)![PapelDeCor.TextoSobreDestaque].Should().Be(Colors.White, id);
    }

    [Theory]
    [InlineData("#F59F00", false)]
    [InlineData("#3574F0", true)]
    [InlineData("#E8590C", true)]
    public void Cor_de_destaque_do_usuario_escolhe_o_texto_que_se_le(string hex, bool branco)
    {
        var ajuste = new AjusteDeDestaque { Cor = AjusteDeDestaque.Ler(hex) };
        var tema = ajuste.Ajustar(_catalogo.Buscar(CatalogoDeTemas.IdEscuro)!);

        (tema[PapelDeCor.TextoSobreDestaque] == Colors.White).Should().Be(branco);
        Contraste.Razao(tema[PapelDeCor.TextoSobreDestaque], tema[PapelDeCor.Destaque]).Should().BeGreaterThanOrEqualTo(Contraste.TextoGrandeOuControle);
    }

    [Fact]
    public void Dicionario_leva_o_texto_escuro_aos_controles_do_WPF_UI_so_no_Amarelo() => WpfDeTeste.Executar(() =>
    {
        var amarelo = _catalogo.Buscar("amarelo-claro")!;
        var recursos = DicionarioDoTema.Montar(amarelo);
        foreach (var chave in new[] { "Tema.TextoSobreCor", "AccentButtonForeground", "ToggleSwitchKnobFillOn", "CheckBoxCheckGlyphForeground" })
            ((SolidColorBrush)recursos[chave]).Color.Should().Be(amarelo[PapelDeCor.TextoSobreDestaque], chave);

        var laranja = DicionarioDoTema.Montar(_catalogo.Buscar("grafite-claro")!);
        ((SolidColorBrush)laranja["AccentButtonForeground"]).Color.Should().Be(Colors.White);
        laranja.Contains("ToggleSwitchKnobFillOn").Should().BeFalse("com texto branco o interruptor fica como o WPF UI desenha");
    });
}
