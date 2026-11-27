namespace GitStation.Core.Operacoes.Rebase;

public enum PassoDeRebase { Continuar, Pular, Abortar }

public sealed record PedidoDeControleDeRebase(Projeto Projeto, PassoDeRebase Passo);

public sealed class ControlarRebase(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PedidoDeControleDeRebase, Nada>(projetos, dialogos, progresso)
{
    public override string Id => "git.controlar-rebase";
    public override string Nome => "Rebase em andamento";
    public override bool Destrutiva => true;

    public override IReadOnlyList<Projeto> ProjetosAlvo(PedidoDeControleDeRebase opcoes) => [opcoes.Projeto];

    protected override Task<Previa?> MontarPreviaAsync(PedidoDeControleDeRebase opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(opcoes.Passo switch
        {
            PassoDeRebase.Pular => new("Pular commit", "O commit atual e as resoluções feitas para ele serão descartados.", [opcoes.Projeto.Nome]),
            PassoDeRebase.Abortar => new("Abortar rebase", "Volta ao estado anterior ao rebase e descarta as resoluções feitas durante ele.", [opcoes.Projeto.Nome]),
            _ => null,
        });

    protected override async Task<ResultadoDoProjeto<Nada>> ExecutarEmProjeto(Projeto projeto, PedidoDeControleDeRebase opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (!await consultas.RebaseEmAndamentoAsync(repo, cancelar))
            return ResultadoDoProjeto<Nada>.Falha("Nenhum rebase em andamento.");

        var opcao = opcoes.Passo switch
        {
            PassoDeRebase.Continuar => "--continue",
            PassoDeRebase.Pular => "--skip",
            PassoDeRebase.Abortar => "--abort",
            _ => throw new ArgumentOutOfRangeException(nameof(opcoes)),
        };
        var resultado = await git.ExecutarAsync(Git.Em(repo).Config("core.editor", "true").Comando("rebase").Opcao(opcao), cancelar);
        if (!resultado.EhOk) return ResultadoDoProjeto<Nada>.Falha(resultado.Erro);
        return ResultadoDoProjeto<Nada>.Ok(default, "Comando de rebase concluído.");
    }
}
