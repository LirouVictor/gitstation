using GitStation.Core.Operacoes.Rebase;

namespace GitStation.Core.Operacoes.Pull;

public sealed record OpcoesDePullComRebase;

public sealed class PullComRebaseEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git,
    ConsultasGit consultas, ConflitoDeRebase conflito)
    : OperacaoEmLote<OpcoesDePullComRebase, ResultadoDeRebase>(projetos, dialogos, progresso)
{
    public override string Id => "git.pull-rebase";
    public override string Nome => "Pull com rebase";
    public override bool Destrutiva => true;

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDePullComRebase opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(new Previa(Nome, "Atualiza a branch pelo upstream e reaplica os commits locais sobre ele. Guarde alterações locais antes de continuar.",
            [.. alvo.Select(p => p.Nome)]));

    protected override async Task<ResultadoDoProjeto<ResultadoDeRebase>> ExecutarEmProjeto(
        Projeto projeto, OpcoesDePullComRebase opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return ResultadoDoProjeto<ResultadoDeRebase>.Falha("Faça checkout de uma branch antes do pull.");
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<ResultadoDeRebase>.Falha(andamento);

        var upstream = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--abbrev-ref")
            .Opcao("--symbolic-full-name").Argumento("@{upstream}"), cancelar);
        if (!upstream.Sucesso)
            return ResultadoDoProjeto<ResultadoDeRebase>.Falha("A branch atual está sem upstream.", null, "Defina o remoto e a branch que ela deve acompanhar.");
        var baseRemota = upstream.PrimeiraLinha().Trim();

        var pull = await git.ExecutarAsync(Git.Em(repo).Comando("pull").Opcao("--rebase").Opcao("--ff")
            .Opcao("--no-autostash").Opcao("--progress").ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (pull.EhOk) return ResultadoDoProjeto<ResultadoDeRebase>.Ok(new(baseRemota), $"{branch} atualizada com rebase sobre {baseRemota}");
        if (!await consultas.RebaseEmAndamentoAsync(repo, cancelar))
            return ResultadoDoProjeto<ResultadoDeRebase>.Falha(pull.Erro);

        return await conflito.ConduzirAsync(projeto, new AlvoDoRebase(branch, "@{upstream}", baseRemota, PermitePausar: true), cancelar);
    }
}
