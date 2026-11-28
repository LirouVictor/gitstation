using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Tests;

public sealed class MudancaMonacoTests
{
    // Substituição 5..6 → 5..7, inserção pura depois da linha 20 (21..22) e remoção pura das linhas 30..31 (antes da 25).
    static readonly MudancaMonaco[] Mudancas = [new(5, 6, 5, 7), new(19, 0, 21, 22), new(30, 31, 25, 0)];

    [Fact]
    public void Sem_selecao_leva_a_mudanca_atual_inteira()
    {
        var (esq, dir) = MudancaMonaco.Linhas(Mudancas, null, 0, 1);
        esq.Should().BeEquivalentTo([5, 6]);
        dir.Should().BeEquivalentTo([5, 6, 7]);
    }

    [Fact]
    public void Sem_mudanca_atual_usa_a_do_cursor_inclusive_remocao_pura()
    {
        MudancaMonaco.Linhas(Mudancas, null, -1, 22).Direita.Should().BeEquivalentTo([21, 22]);
        var (esq, dir) = MudancaMonaco.Linhas(Mudancas, null, -1, 25);
        esq.Should().BeEquivalentTo([30, 31]);
        dir.Should().BeEmpty();
    }

    [Fact]
    public void Selecao_parcial_na_direita_leva_so_as_linhas_novas_selecionadas()
    {
        var (esq, dir) = MudancaMonaco.Linhas(Mudancas, (true, 6, 6), -1, 6);
        esq.Should().BeEmpty();
        dir.Should().BeEquivalentTo([6]);
    }

    [Fact]
    public void Selecao_que_cobre_a_mudanca_leva_tambem_o_outro_lado()
    {
        var (esq, dir) = MudancaMonaco.Linhas(Mudancas, (true, 4, 26), -1, 4);
        esq.Should().BeEquivalentTo([5, 6, 30, 31]);
        dir.Should().BeEquivalentTo([5, 6, 7, 21, 22]);
    }

    [Fact]
    public void Selecao_na_esquerda_vale_para_as_linhas_removidas()
    {
        var (esq, dir) = MudancaMonaco.Linhas(Mudancas, (false, 31, 31), -1, 1);
        esq.Should().BeEquivalentTo([31]);
        dir.Should().BeEmpty();
    }
}
