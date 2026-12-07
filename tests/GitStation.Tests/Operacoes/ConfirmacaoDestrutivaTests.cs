using GitStation.Core.Operacoes.EmAndamento;

namespace GitStation.Tests.Operacoes;

public sealed class ConfirmacaoDestrutivaTests
{
    sealed class OperacaoComPrevia(IProjetos projetos, DialogosFalsos dialogos, bool destrutiva)
        : OperacaoEmLote<int, int>(projetos, dialogos, new ProgressoNulo())
    {
        public override string Id => "teste.previa";

        public override string Nome => "Com prévia";

        public override bool Destrutiva => destrutiva;

        protected override Task<Previa?> MontarPreviaAsync(int opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
            Task.FromResult<Previa?>(new Previa("Título", "Mensagem", []));

        protected override Task<ResultadoDoProjeto<int>> ExecutarEmProjeto(Projeto projeto, int opcoes, CancellationToken cancelar) =>
            Task.FromResult(ResultadoDoProjeto<int>.Ok(opcoes));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Previa_de_operacao_destrutiva_chega_marcada_ao_dialogo(bool destrutiva)
    {
        var dialogos = new DialogosFalsos();
        var projetos = new ProjetosEmMemoria([new Projeto("p", @"C:\p")]);
        projetos.Marcar(@"C:\p", true);

        await new OperacaoComPrevia(projetos, dialogos, destrutiva).ExecutarAsync(1);

        dialogos.Previas.Should().ContainSingle().Which.Destrutiva.Should().Be(destrutiva);
    }

    [Fact]
    public async Task Abortar_e_pular_na_operacao_em_andamento_pedem_confirmacao_destrutiva()
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = GitDeTeste.Criar();
        var projetos = new ProjetosEmMemoria([repo.ComoProjeto()]);
        var dialogos = new DialogosFalsos { RespostaDaConfirmacao = false };
        var operacao = new ControlarOperacaoEmAndamento(projetos, dialogos, new ProgressoNulo(), git, new ConsultasGit(git));

        await operacao.ExecutarAsync(new PedidoDeControle(repo.ComoProjeto(), PassoDaOperacao.Abortar));
        await operacao.ExecutarAsync(new PedidoDeControle(repo.ComoProjeto(), PassoDaOperacao.Pular));

        dialogos.Previas.Select(p => p.Destrutiva).Should().Equal(true, true);
    }
}
