using GitStation.Core.Personalizacao;

namespace GitStation.Tests.Personalizacao;

public sealed class FonteDoEditorTests
{
    [Fact]
    public void Sem_escolha_vale_a_cascadia_mono_em_13_sem_ligaduras()
    {
        var fonte = FonteDoEditor.De(new PreferenciasDeAparencia());

        fonte.Should().Be(new FonteDoEditor("Cascadia Mono", 13, false));
        fonte.ComAlternativas().Should().Equal("Cascadia Mono", "Consolas", "Courier New");
    }

    [Theory]
    [InlineData(4, 9)]
    [InlineData(16, 16)]
    [InlineData(60, 24)]
    public void Tamanho_fica_dentro_da_faixa(int pedido, int esperado) =>
        FonteDoEditor.De(new PreferenciasDeAparencia { TamanhoDoEditor = pedido }).Tamanho.Should().Be(esperado);

    [Fact]
    public void Escolhida_vem_primeiro_e_as_alternativas_nao_se_repetem()
    {
        var fonte = FonteDoEditor.De(new PreferenciasDeAparencia { FamiliaDoEditor = " consolas ", LigadurasNoEditor = true });

        fonte.Familia.Should().Be("consolas");
        fonte.Ligaduras.Should().BeTrue();
        fonte.ComAlternativas().Should().Equal("consolas", "Cascadia Mono", "Courier New");
    }

    [Fact]
    public void Preferencias_antigas_sem_os_campos_da_fonte_abrem_no_padrao()
    {
        var lido = System.Text.Json.JsonSerializer.Deserialize<PreferenciasDeAparencia>("""{"Modo":"Escuro","TemaDoEditor":"dracula"}""")!;

        FonteDoEditor.De(lido).Should().Be(new FonteDoEditor("Cascadia Mono", 13, false));
    }
}
