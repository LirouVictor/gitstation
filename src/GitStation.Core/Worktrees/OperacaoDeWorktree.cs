namespace GitStation.Core.Worktrees;

/// <summary>
/// Uma ação de worktree num repositório (criar, remover, bloquear, limpar registros) passando pelo coordenador, como as outras
/// operações: log na Saída, uma operação por vez e a grade relida no fim.
/// </summary>
public sealed class OperacaoDeWorktree<T>(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, Projeto destino,
    string nome, bool destrutiva, Func<CancellationToken, Task<Resultado<T>>> executar, Func<T, string> descrever)
    : OperacaoEmLote<Nada, T>(projetos, dialogos, progresso)
{
    public override string Id => "git.worktree";

    public override string Nome => nome;

    public override bool Destrutiva => destrutiva;

    public override IReadOnlyList<Projeto> ProjetosAlvo(Nada opcoes) => [destino];

    protected override async Task<ResultadoDoProjeto<T>> ExecutarEmProjeto(Projeto projeto, Nada opcoes, CancellationToken cancelar)
    {
        var resultado = await executar(cancelar);
        return resultado.EhOk ? ResultadoDoProjeto<T>.Ok(resultado.Valor, descrever(resultado.Valor)) : ResultadoDoProjeto<T>.Falha(resultado.Erro);
    }
}
