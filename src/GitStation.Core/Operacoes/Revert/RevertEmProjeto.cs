namespace GitStation.Core.Operacoes.Revert;

public sealed record PaiDoMerge(int Numero, string Sha, string Assunto);
public sealed record PlanoDeRevert(Projeto Projeto, string Branch, string Head, string Sha, IReadOnlyList<PaiDoMerge> Pais, int? Pai = null);

public sealed class RevertEmProjeto(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PlanoDeRevert, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.revert";

    public override string Nome => "Reverter commit";

    public override IReadOnlyList<Projeto> ProjetosAlvo(PlanoDeRevert opcoes) => [opcoes.Projeto];

    public async Task<Resultado<PlanoDeRevert>> PrepararAsync(Projeto projeto, string revisao, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Resultado.Falha<PlanoDeRevert>("Faça checkout de uma branch antes de reverter.");
        var head = await ResolverAsync(repo, "HEAD", cancelar);
        if (!head.EhOk) return Resultado.Falha<PlanoDeRevert>(head.Erro);
        var sha = await ResolverAsync(repo, revisao, cancelar);
        if (!sha.EhOk) return Resultado.Falha<PlanoDeRevert>(sha.Erro);
        var origem = Git.Em(repo).Comando("log").Opcao("-1");
        var dados = await git.ExecutarAsync(origem.Opcao("--format=%P").Argumento(sha.Valor).Opcao("--"), cancelar);
        if (!dados.EhOk) return Resultado.Falha<PlanoDeRevert>(dados.Erro);
        var hashes = dados.Valor.PrimeiraLinha().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pais = new List<PaiDoMerge>();
        for (var i = 0; hashes.Length > 1 && i < hashes.Length; i++)
        {
            var assunto = await git.ExecutarAsync(origem.Opcao("--format=%s").Argumento(hashes[i]).Opcao("--"), cancelar);
            if (!assunto.EhOk) return Resultado.Falha<PlanoDeRevert>(assunto.Erro);
            pais.Add(new(i + 1, hashes[i], assunto.Valor.PrimeiraLinha()));
        }
        return Resultado.Ok(new PlanoDeRevert(projeto, branch, head.Valor, sha.Valor, pais));
    }

    protected override Erro? Validar(PlanoDeRevert plano, IReadOnlyList<Projeto> alvo) =>
        plano.Pais.Count == 0 ? (plano.Pai is null ? null : new Erro("Este commit não é um merge."))
        : plano.Pais.Any(p => p.Numero == plano.Pai) ? null : new Erro("Escolha o pai a preservar como base.");

    protected override Task<Previa?> MontarPreviaAsync(PlanoDeRevert plano, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var pai = plano.Pais.FirstOrDefault(p => p.Numero == plano.Pai);
        return Task.FromResult<Previa?>(new(Nome, "Cria um commit com as alterações inversas na branch atual.",
            pai is null ? [plano.Projeto.Nome, plano.Branch, plano.Sha]
                : [plano.Projeto.Nome, plano.Branch, plano.Sha, $"Pai {pai.Numero}: {pai.Sha} · {pai.Assunto}"]));
    }

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, PlanoDeRevert plano, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<string>.Falha(andamento);
        if ((await consultas.PendenciasAsync(repo, cancelar)).Count > 0)
            return ResultadoDoProjeto<string>.Falha("Guarde as alterações locais antes de reverter.");

        var head = await ResolverAsync(repo, "HEAD", cancelar);
        if (!head.EhOk) return ResultadoDoProjeto<string>.Falha(head.Erro);
        if (head.Valor != plano.Head || await consultas.BranchAtualAsync(repo, cancelar) != plano.Branch)
            return ResultadoDoProjeto<string>.Falha("A branch ou o commit atual mudou depois da prévia.");
        var args = Git.Em(repo).Comando("revert").Opcao("--no-edit");
        if (plano.Pai is int pai) args = args.Opcao("--mainline", pai.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var revert = await git.ExecutarAsync(args.Caminhos([plano.Sha]), cancelar);
        if (revert.EhOk) return ResultadoDoProjeto<string>.Ok(plano.Sha, "Commit de reversão criado.");

        if (!await consultas.RefVerificaAsync(repo, "REVERT_HEAD", CancellationToken.None)) return ResultadoDoProjeto<string>.Falha(revert.Erro);
        var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("revert").Opcao("--abort"), CancellationToken.None);
        return abortou.EhOk
            ? ResultadoDoProjeto<string>.Falha("Reversão interrompida", "O Git restaurou o estado anterior. Confira se o commit pode ser revertido sem conflitos.")
            : ResultadoDoProjeto<string>.Falha(abortou.Erro);
    }

    async Task<Resultado<string>> ResolverAsync(string repo, string revisao, CancellationToken cancelar)
    {
        var lido = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options")
            .Argumento(revisao + "^{commit}"), cancelar);
        return lido.Mapear(s => s.PrimeiraLinha().Trim());
    }
}
