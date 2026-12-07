namespace GitStation.Tests.Diff;

public sealed class ConsultaDoLadoTests
{
    static readonly LadosConflito Merge = new() { TituloAtual = "develop", TituloEntrando = "feature/x", RevisaoEntrando = "MERGE_HEAD" };

    [Theory]
    [InlineData("UU", true, true)]
    [InlineData("AA", true, true)]
    [InlineData("DU", false, true)]
    [InlineData("UA", false, true)]
    [InlineData("UD", true, false)]
    [InlineData("AU", true, false)]
    [InlineData("DD", false, false)]
    public void Lado_sem_o_arquivo_fica_sem_blame(string codigo, bool atual, bool entrando)
    {
        Merge.ConsultaAtual(codigo).Disponivel.Should().Be(atual);
        Merge.ConsultaEntrando(codigo).Disponivel.Should().Be(entrando);
    }

    [Fact]
    public void Cada_lado_usa_a_propria_revisao()
    {
        Merge.ConsultaAtual("UU").Should().Be(new ConsultaDoLado("HEAD", null));
        Merge.ConsultaEntrando("UU").Should().Be(new ConsultaDoLado("MERGE_HEAD", null));
    }

    [Fact]
    public void Motivo_diz_qual_lado_nao_tem_o_arquivo()
    {
        Merge.ConsultaAtual("DU").Motivo.Should().Be("develop não tem este arquivo (excluído de um lado, alterado do outro): não há blame nem histórico dele deste lado.");
        Merge.ConsultaEntrando("AU").Motivo.Should().StartWith("feature/x não tem este arquivo");
    }

    [Fact]
    public void Sem_commit_do_lado_que_vem_explica_o_motivo()
    {
        var stash = new LadosConflito { TituloEntrando = "Stash" };

        stash.ConsultaEntrando("UU").Should().Be(new ConsultaDoLado(null, "Nesta operação não há um commit de Stash para consultar o blame e o histórico."));
    }
}
