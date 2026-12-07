namespace GitStation.Core.Operacoes.ComDevelop;

/// <param name="Base">Branch a trazer para a atual (padrão develop).</param>
/// <param name="GuardarAlteracoes">Alterações locais vão para o stash antes e voltam no fim.</param>
public sealed record OpcoesDeComDevelop(string Base = "develop", bool GuardarAlteracoes = true, bool AtualizarDoOrigin = true);

public sealed record ResultadoDeComDevelop(string Base, bool SolucaoManual = false);

/// <summary>
/// Atualiza a base pelo origin sem sair da branch atual e faz merge dela na atual. Conflito pergunta ao usuário
/// (continuar depois de resolver, pular ou abortar tudo); o seguro é abortar o merge.
/// </summary>
public sealed class ComDevelopEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas,
    GuardaDePendencias guarda, IResolvedorDeConflitos resolvedor)
    : OperacaoEmLote<OpcoesDeComDevelop, ResultadoDeComDevelop>(projetos, dialogos, progresso)
{
    public override string Id => "git.merge-local";

    public override string Nome => Mensagens.Ler("MesclarNome");

    protected override async Task<Erro?> ValidarAsync(OpcoesDeComDevelop opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        await consultas.NomeDeBranchValidoAsync(opcoes.Base, cancelar) ? Validar(opcoes, alvo) : new Erro(Mensagens.Formatar("BranchNomeInvalido", opcoes.Base));

    protected override async Task<ResultadoDoProjeto<ResultadoDeComDevelop>> ExecutarEmProjeto(Projeto projeto, OpcoesDeComDevelop opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var atual = await consultas.BranchAtualAsync(repo, cancelar);
        if (atual.Length == 0) return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(Mensagens.Ler("DetachedSemBranch"), null, Mensagens.Ler("FacaCheckoutAntes"));
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento) return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(Mensagens.Formatar("ConcluaOuAborteAntes", andamento));
        if (atual == opcoes.Base) return ResultadoDoProjeto<ResultadoDeComDevelop>.Aviso(Mensagens.Formatar("MesclarJaEsta", opcoes.Base));

        if (opcoes.AtualizarDoOrigin) await consultas.AtualizarRefsAsync(repo, cancelar);
        var origem = await EscolherOrigemAsync(repo, opcoes.Base, opcoes.AtualizarDoOrigin, cancelar);
        if (origem is null) return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(Mensagens.Formatar("BranchNaoExiste", opcoes.Base));

        if (!opcoes.GuardarAlteracoes && (await consultas.PendenciasAsync(repo, cancelar)).Count > 0)
            return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(Mensagens.Ler("HaAlteracoesLocais"), null, Mensagens.Ler("GuardeOuMarque"));

        var guardou = opcoes.GuardarAlteracoes
            ? await guarda.GuardarAsync(repo, Mensagens.Formatar("StashAntesDoMerge", opcoes.Base, atual), cancelar)
            : Resultado.Ok<string?>(null);
        if (!guardou.EhOk) return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(guardou.Erro);

        var resultado = await MesclarAsync(projeto, atual, origem.Value, opcoes.Base, cancelar);
        if (guardou.Valor is not { } hash) return resultado;
        return await guarda.DevolverAsync(repo, hash) switch
        {
            RestauracaoDePendencias.NaoAplicado => resultado with
            {
                Situacao = Situacao.Erro,
                Mensagem = resultado.Mensagem + Mensagens.Ler("StashNaoRestauradoMensagem"),
                Erro = new Erro(Mensagens.Ler("StashNaoRestaurado"), Mensagens.Ler("StashAlteracoesGuardadas"), Mensagens.Ler("StashVejaLista")),
            },
            RestauracaoDePendencias.AplicadoMantido => resultado with
            {
                Situacao = resultado.Situacao == Situacao.Ok ? Situacao.Aviso : resultado.Situacao,
                Mensagem = resultado.Mensagem + Mensagens.Ler("StashDevolvidas"),
            },
            _ => resultado,
        };
    }

    // Atualiza a base local pelo origin sem trocar de branch; se divergiu, mescla origin/base.
    async Task<(string Ref, string Nome)?> EscolherOrigemAsync(string repo, string baseBr, bool atualizarDoOrigin, CancellationToken cancelar)
    {
        if (!atualizarDoOrigin)
            return await consultas.RefExisteAsync(repo, "refs/heads/" + baseBr, cancelar) ? ("refs/heads/" + baseBr, baseBr) : null;

        var temOrigin = await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + baseBr, cancelar);
        var temLocal = await consultas.RefExisteAsync(repo, "refs/heads/" + baseBr, cancelar);
        if (!temOrigin) return temLocal ? ("refs/heads/" + baseBr, baseBr) : null;

        var local = "refs/heads/" + baseBr;
        var atualizou = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("fetch").Argumento("origin").Argumento($"{local}:{local}").ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return atualizou.Sucesso ? (local, baseBr) : ("refs/remotes/origin/" + baseBr, "origin/" + baseBr);
    }

    async Task<ResultadoDoProjeto<ResultadoDeComDevelop>> MesclarAsync(Projeto projeto, string atual, (string Ref, string Nome) origem, string baseBr, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var merge = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("merge").Opcao("--no-edit").Argumento(origem.Ref).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (merge.Sucesso) return ResultadoDoProjeto<ResultadoDeComDevelop>.Ok(new(baseBr), Mensagens.Formatar("MesclarMesclada", origem.Nome, atual));
        if (!await consultas.RefVerificaAsync(repo, "MERGE_HEAD", cancelar))
            return ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(new Erro(Mensagens.Ler("MesclarFalhouSemIniciar"), merge.TextoErro.Trim()));

        return await ConduzirConflitoAsync(projeto, atual, origem.Nome, baseBr, cancelar);
    }

    async Task<ResultadoDoProjeto<ResultadoDeComDevelop>> ConduzirConflitoAsync(Projeto projeto, string atual, string nome, string baseBr, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        string? aviso = null;
        while (true)
        {
            var conflito = new ConflitoDoGit("Merge", projeto, Mensagens.Formatar("MesclarConflitoAo", nome, atual), await consultas.StatusCurtoAsync(repo, cancelar), aviso,
                Mensagens.Ler("MesclarContinuar"), Mensagens.Ler("MesclarAbortarESeguir"), Mensagens.Ler("MesclarAbortarTudo"));
            var decisao = await resolvedor.DecidirAsync(conflito, cancelar);
            if (decisao != DecisaoDeConflito.Continuar) return await AbortarAsync(repo, decisao);

            if (await consultas.TemConflitoAsync(repo, cancelar)) { aviso = Mensagens.Ler("AindaHaConflitos"); continue; }
            var pronto = Mensagens.Formatar("MesclarSolucaoManual", nome, atual);
            if (!await consultas.RefVerificaAsync(repo, "MERGE_HEAD", cancelar)) return ResultadoDoProjeto<ResultadoDeComDevelop>.Ok(new(baseBr, true), pronto);

            var fim = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("commit").Opcao("--no-edit"), cancelar);
            if (fim.Sucesso) return ResultadoDoProjeto<ResultadoDeComDevelop>.Ok(new(baseBr, true), pronto);
            aviso = fim.TextoErro.Trim();
        }
    }

    async Task<ResultadoDoProjeto<ResultadoDeComDevelop>> AbortarAsync(string repo, DecisaoDeConflito decisao)
    {
        await git.ExecutarBrutoAsync(Git.Em(repo).Comando("merge").Opcao("--abort"));
        var falha = ResultadoDoProjeto<ResultadoDeComDevelop>.Falha(Mensagens.Ler("MesclarAbortado"), Mensagens.Ler("BranchVoltou"));
        return decisao == DecisaoDeConflito.Pular
            ? falha
            : falha with { Mensagem = Mensagens.Ler("MesclarAbortadoRestantes"), InterromperLote = true };
    }
}
