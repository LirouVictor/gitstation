namespace GitStation.Core.Operacoes.Rebase;

public sealed record OpcoesDeRebase(string Base)
{
    internal bool SoOrigin => Base.StartsWith("origin/", StringComparison.Ordinal);
    internal string NomeDaBranch => SoOrigin ? Base["origin/".Length..] : Base;
}

/// <param name="Sobre">Onde a branch foi rebaseada ("develop" ou "origin/develop").</param>
public sealed record ResultadoDeRebase(string Sobre, bool SolucaoManual = false);

/// <summary>
/// Alterações locais vão para o stash, a base é atualizada pelo origin sem sair da branch, o rebase roda e as alterações voltam.
/// Reescreve histórico: sujeito à proteção de branches.
/// </summary>
public sealed class RebaseEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, GuardaDePendencias guarda, ConflitoDeRebase conflito)
    : OperacaoEmLote<OpcoesDeRebase, ResultadoDeRebase>(projetos, dialogos, progresso)
{
    public override string Id => "git.rebase";

    public override string Nome => "Rebase";

    public override bool Destrutiva => true;

    protected override async Task<Erro?> ValidarAsync(OpcoesDeRebase opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        await consultas.NomeDeBranchValidoAsync(opcoes.NomeDaBranch, cancelar)
            ? Validar(opcoes, alvo)
            : new Erro(Mensagens.Formatar("BranchNomeInvalido", opcoes.Base));

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeRebase opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(new Previa("Rebase", Mensagens.Formatar("RebasePergunta", opcoes.Base), [.. alvo.Select(p => p.Nome)]));

    protected override async Task<ResultadoDoProjeto<ResultadoDeRebase>> ExecutarEmProjeto(Projeto projeto, OpcoesDeRebase opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        if (atual.Length == 0) return ResultadoDoProjeto<ResultadoDeRebase>.Falha(Mensagens.Ler("RebaseDetached"), null, Mensagens.Ler("FacaCheckoutAntes"));
        if (await consultas.RebaseEmAndamentoAsync(repo, cancelar)) return ResultadoDoProjeto<ResultadoDeRebase>.Falha(Mensagens.Ler("RebaseJaHavia"), null, Mensagens.Ler("ConcluaOuAborte"));

        await consultas.AtualizarRefsAsync(repo, cancelar);
        var baseBr = opcoes.NomeDaBranch;
        var temOrigin = await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + baseBr, cancelar);
        if (!temOrigin && (opcoes.SoOrigin || !await consultas.RefExisteAsync(repo, "refs/heads/" + baseBr, cancelar)))
            return ResultadoDoProjeto<ResultadoDeRebase>.Falha(Mensagens.Formatar("BranchNaoExiste", opcoes.Base));

        var guardou = await guarda.GuardarAsync(repo, Mensagens.Formatar("StashAntesDoRebase", atual, opcoes.Base), cancelar);
        if (!guardou.EhOk) return ResultadoDoProjeto<ResultadoDeRebase>.Falha(guardou.Erro);

        var resultado = atual == baseBr && !opcoes.SoOrigin
            ? await SoPullAsync(repo, baseBr, temOrigin, cancelar)
            : await RebasearAsync(projeto, atual, opcoes, temOrigin, cancelar);
        if (guardou.Valor is not { } hash) return resultado;
        return await guarda.DevolverAsync(repo, hash) switch
        {
            RestauracaoDePendencias.NaoAplicado => ComStashPreso(resultado),
            RestauracaoDePendencias.AplicadoMantido => resultado with
            {
                Situacao = resultado.Situacao == Situacao.Ok ? Situacao.Aviso : resultado.Situacao,
                Mensagem = resultado.Mensagem + Mensagens.Ler("StashDevolvidas"),
            },
            _ => resultado,
        };
    }

    protected override Task<ConclusaoDoLote<ResultadoDeRebase>> ConcluirAsync(
        OpcoesDeRebase opcoes, IReadOnlyList<ItemDoLote<ResultadoDeRebase>> itens, bool interrompido, CancellationToken cancelar) =>
        Task.FromResult(new ConclusaoDoLote<ResultadoDeRebase>
        {
            Observacoes = [new(Mensagens.Ler("RebaseReescreve"))],
        });

    async Task<ResultadoDoProjeto<ResultadoDeRebase>> SoPullAsync(string repo, string baseBr, bool temOrigin, CancellationToken cancelar)
    {
        if (!temOrigin) return ResultadoDoProjeto<ResultadoDeRebase>.Aviso(Mensagens.Formatar("RebaseJaEstavaSemOrigin", baseBr), new(baseBr));

        var pull = await git.ExecutarAsync(Git.Em(repo).Comando("pull").Opcao("--ff-only").Argumento("origin").Argumento(baseBr).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return pull.EhOk
            ? ResultadoDoProjeto<ResultadoDeRebase>.Ok(new(baseBr), Mensagens.Formatar("RebaseJaEstavaPull", baseBr))
            : ResultadoDoProjeto<ResultadoDeRebase>.Falha(new Erro(Mensagens.Formatar("RebaseJaEstavaSemFf", baseBr), pull.Erro.ToString(), Mensagens.Ler("ResolvaManualmente")));
    }

    async Task<ResultadoDoProjeto<ResultadoDeRebase>> RebasearAsync(Projeto projeto, string atual, OpcoesDeRebase opcoes, bool temOrigin, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var (onto, nome, aviso) = opcoes.SoOrigin
            ? ("refs/remotes/" + opcoes.Base, opcoes.Base, null)
            : await AtualizarBaseAsync(repo, opcoes.Base, temOrigin, cancelar);

        var rebase = await git.ExecutarAsync(Git.Em(repo).Comando("rebase").Opcao("--end-of-options").Argumento(onto).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        var resultado = await DesfechoAsync(rebase, projeto, new(atual, onto, nome), cancelar);
        if (aviso is null || resultado.Situacao != Situacao.Ok) return resultado;
        return resultado with { Situacao = Situacao.Aviso, Mensagem = $"{resultado.Mensagem}; {aviso}" };
    }

    async Task<ResultadoDoProjeto<ResultadoDeRebase>> DesfechoAsync(Resultado<SaidaProcesso> rebase, Projeto projeto, AlvoDoRebase alvo, CancellationToken cancelar)
    {
        if (rebase.EhOk) return ResultadoDoProjeto<ResultadoDeRebase>.Ok(new(alvo.OntoNome), Mensagens.Formatar("RebaseRebaseada", alvo.Atual, alvo.OntoNome));

        return await consultas.RebaseEmAndamentoAsync(projeto.Caminho, cancelar)
            ? await conflito.ConduzirAsync(projeto, alvo, cancelar)
            : ResultadoDoProjeto<ResultadoDeRebase>.Falha(new Erro(Mensagens.Ler("RebaseFalhouSemIniciar"), rebase.Erro.ToString()));
    }

    // Atualiza a base local sem sair da branch; se ela divergiu do origin, o rebase vai sobre origin/base.
    async Task<(string Onto, string Nome, string? Aviso)> AtualizarBaseAsync(string repo, string baseBr, bool temOrigin, CancellationToken cancelar)
    {
        var local = "refs/heads/" + baseBr;
        if (!temOrigin) return (local, baseBr, Mensagens.Formatar("RebaseSemOriginLocal", baseBr));

        var fetch = await git.ExecutarAsync(Git.Em(repo).Comando("fetch").Argumento("origin").Argumento($"{local}:{local}").ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return fetch.EhOk
            ? (local, baseBr, null)
            : ("refs/remotes/origin/" + baseBr, "origin/" + baseBr, Mensagens.Formatar("RebaseDivergiu", baseBr));
    }

    static ResultadoDoProjeto<ResultadoDeRebase> ComStashPreso(ResultadoDoProjeto<ResultadoDeRebase> resultado) =>
        resultado with
        {
            Situacao = Situacao.Erro,
            Mensagem = resultado.Mensagem + Mensagens.Ler("StashNaoRestauradoMensagem"),
            Erro = new Erro(Mensagens.Ler("StashNaoRestaurado"), Mensagens.Ler("StashAlteracoesGuardadas"), Mensagens.Ler("StashVejaLista")),
        };
}
