namespace GitStation.Core.Operacoes.Reset;

public enum ModoDeReset { Soft, Mixed, Hard }

public sealed record PlanoDeReset(Projeto Projeto, string Branch, string Head, string Destino, ModoDeReset Modo);

public sealed class ResetEmProjeto(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PlanoDeReset, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.reset";
    public override string Nome => "Reset para este commit";
    public override bool Destrutiva => true;

    public override IReadOnlyList<Projeto> ProjetosAlvo(PlanoDeReset opcoes) => [opcoes.Projeto];

    public async Task<Resultado<PlanoDeReset>> PrepararAsync(Projeto projeto, string revisao, ModoDeReset modo, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Resultado.Falha<PlanoDeReset>("Faça checkout de uma branch antes do reset");
        var head = await ResolverAsync(repo, "HEAD", cancelar);
        if (!head.EhOk) return Resultado.Falha<PlanoDeReset>(head.Erro);
        var destino = await ResolverAsync(repo, revisao, cancelar);
        if (!destino.EhOk) return Resultado.Falha<PlanoDeReset>(destino.Erro);
        return Resultado.Ok(new PlanoDeReset(projeto, branch, head.Valor, destino.Valor, modo));
    }

    protected override Task<Previa?> MontarPreviaAsync(PlanoDeReset opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(new Previa($"Confirmar reset --{opcoes.Modo.ToString().ToLowerInvariant()}", Efeito(opcoes.Modo),
            [opcoes.Projeto.Nome, $"Branch: {opcoes.Branch}", $"De: {opcoes.Head}", $"Para: {opcoes.Destino}"]));

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, PlanoDeReset opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<string>.Falha(andamento);
        var head = await ResolverAsync(repo, "HEAD", cancelar);
        if (!head.EhOk) return ResultadoDoProjeto<string>.Falha(head.Erro);
        if (head.Valor != opcoes.Head || await consultas.BranchAtualAsync(repo, cancelar) != opcoes.Branch)
            return ResultadoDoProjeto<string>.Falha("A branch ou o commit atual mudou depois da prévia. Abra o reset novamente.");

        string? backup = null;
        if (opcoes.Modo == ModoDeReset.Hard)
        {
            backup = $"backup/reset-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}";
            var criou = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Argumento(backup).Argumento(head.Valor), cancelar);
            if (!criou.EhOk) return ResultadoDoProjeto<string>.Falha(criou.Erro);
        }

        var reset = await git.ExecutarAsync(Git.Em(repo).Comando("reset")
            .Opcao("--" + opcoes.Modo.ToString().ToLowerInvariant()).Argumento(opcoes.Destino).Opcao("--"), cancelar);
        if (!reset.EhOk) return ResultadoDoProjeto<string>.Falha(reset.Erro);
        return ResultadoDoProjeto<string>.Ok(opcoes.Destino,
            backup is null ? "Reset local concluído." : $"Reset local concluído. Commit anterior guardado em {backup}.");
    }

    async Task<Resultado<string>> ResolverAsync(string repo, string revisao, CancellationToken cancelar)
    {
        var resultado = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify")
            .Opcao("--end-of-options").Argumento(revisao + "^{commit}"), cancelar);
        return resultado.EhOk ? Resultado.Ok(resultado.Valor.PrimeiraLinha().Trim()) : Resultado.Falha<string>(resultado.Erro);
    }

    public static string Efeito(ModoDeReset modo) => modo switch
    {
        ModoDeReset.Soft => "Move a branch local e mantém o índice e os arquivos como estão.",
        ModoDeReset.Mixed => "Move a branch local e limpa a staging para o commit de destino. Mantém os arquivos da área de trabalho.",
        _ => "Move a branch local e descarta alterações de arquivos rastreados, inclusive na staging. Arquivos não rastreados que bloqueiem o reset também podem ser removidos. O backup guarda o commit anterior, sem as alterações locais.",
    };
}
