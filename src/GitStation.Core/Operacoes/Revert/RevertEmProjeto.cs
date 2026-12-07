namespace GitStation.Core.Operacoes.Revert;

public sealed record PaiDoMerge(int Numero, string Sha, string Assunto);
public sealed record PlanoDeRevert(Projeto Projeto, string Branch, string Head, string Sha, IReadOnlyList<PaiDoMerge> Pais, int? Pai = null);

public sealed class RevertEmProjeto(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<PlanoDeRevert, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.revert";

    public override string Nome => Mensagens.Ler("RevertNome");

    public override IReadOnlyList<Projeto> ProjetosAlvo(PlanoDeRevert opcoes) => [opcoes.Projeto];

    public async Task<Resultado<PlanoDeRevert>> PrepararAsync(Projeto projeto, string revisao, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Resultado.Falha<PlanoDeRevert>(Mensagens.Ler("RevertFacaCheckout"));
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
        plano.Pais.Count == 0 ? (plano.Pai is null ? null : new Erro(Mensagens.Ler("RevertNaoEhMerge")))
        : plano.Pais.Any(p => p.Numero == plano.Pai) ? null : new Erro(Mensagens.Ler("RevertEscolhaPai"));

    protected override Task<Previa?> MontarPreviaAsync(PlanoDeRevert plano, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var pai = plano.Pais.FirstOrDefault(p => p.Numero == plano.Pai);
        return Task.FromResult<Previa?>(new(Nome, Mensagens.Ler("RevertPergunta"),
            pai is null ? [plano.Projeto.Nome, plano.Branch, plano.Sha]
                : [plano.Projeto.Nome, plano.Branch, plano.Sha, $"Pai {pai.Numero}: {pai.Sha} · {pai.Assunto}"]));
    }

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, PlanoDeRevert plano, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<string>.Falha(andamento);
        if ((await consultas.PendenciasAsync(repo, cancelar)).Count > 0)
            return ResultadoDoProjeto<string>.Falha(Mensagens.Ler("RevertGuarde"));

        var head = await ResolverAsync(repo, "HEAD", cancelar);
        if (!head.EhOk) return ResultadoDoProjeto<string>.Falha(head.Erro);
        if (head.Valor != plano.Head || await consultas.BranchAtualAsync(repo, cancelar) != plano.Branch)
            return ResultadoDoProjeto<string>.Falha(Mensagens.Ler("RevertMudou"));
        var args = Git.Em(repo).Comando("revert").Opcao("--no-edit");
        if (plano.Pai is int pai) args = args.Opcao("--mainline", pai.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var revert = await git.ExecutarAsync(args.Caminhos([plano.Sha]), cancelar);
        if (revert.EhOk) return ResultadoDoProjeto<string>.Ok(plano.Sha, Mensagens.Ler("RevertCriado"));

        if (!await consultas.RefVerificaAsync(repo, "REVERT_HEAD", CancellationToken.None)) return ResultadoDoProjeto<string>.Falha(revert.Erro);
        var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("revert").Opcao("--abort"), CancellationToken.None);
        return abortou.EhOk
            ? ResultadoDoProjeto<string>.Falha(Mensagens.Ler("RevertInterrompida"), Mensagens.Ler("RevertRestaurou"))
            : ResultadoDoProjeto<string>.Falha(abortou.Erro);
    }

    async Task<Resultado<string>> ResolverAsync(string repo, string revisao, CancellationToken cancelar)
    {
        var lido = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options")
            .Argumento(revisao + "^{commit}"), cancelar);
        return lido.Mapear(s => s.PrimeiraLinha().Trim());
    }
}
