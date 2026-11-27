namespace GitStation.Core.Operacoes.Revert;

public sealed class RevertEmProjeto(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<string, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.revert";

    public override string Nome => "Reverter commit";

    protected override Erro? Validar(string revisao, IReadOnlyList<Projeto> alvo) =>
        alvo.Count == 1 && !string.IsNullOrWhiteSpace(revisao)
            ? null
            : new Erro("Selecione um único projeto e informe o commit.");

    protected override Task<Previa?> MontarPreviaAsync(string revisao, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(new(Nome, "Cria um commit com as alterações inversas na branch atual.", [alvo[0].Nome, revisao]));

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, string revisao, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if ((await consultas.BranchAtualAsync(repo, cancelar)).Length == 0)
            return ResultadoDoProjeto<string>.Falha("Faça checkout de uma branch antes de reverter.");
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<string>.Falha(andamento);
        if ((await consultas.PendenciasAsync(repo, cancelar)).Count > 0)
            return ResultadoDoProjeto<string>.Falha("Guarde as alterações locais antes de reverter.");

        var alvo = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options")
            .Argumento(revisao + "^{commit}"), cancelar);
        if (!alvo.EhOk) return ResultadoDoProjeto<string>.Falha(alvo.Erro);
        var sha = alvo.Valor.PrimeiraLinha().Trim();
        var revert = await git.ExecutarAsync(Git.Em(repo).Comando("revert").Opcao("--no-edit").Argumento(sha), cancelar);
        if (revert.EhOk) return ResultadoDoProjeto<string>.Ok(sha, "Commit de reversão criado.");

        if (!await consultas.RefVerificaAsync(repo, "REVERT_HEAD", CancellationToken.None)) return ResultadoDoProjeto<string>.Falha(revert.Erro);
        var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("revert").Opcao("--abort"), CancellationToken.None);
        return abortou.EhOk
            ? ResultadoDoProjeto<string>.Falha("Reversão interrompida", "O Git restaurou o estado anterior. Confira se o commit pode ser revertido sem conflitos.")
            : ResultadoDoProjeto<string>.Falha(abortou.Erro);
    }
}
