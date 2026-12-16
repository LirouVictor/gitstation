using GitStation.Core.Operacoes.Tags;
using GitStation.Core.Worktrees;

namespace GitStation.Core.Operacoes.Checkout;

/// <param name="Branch">Nome da branch ou tag; "origin/x" quer a branch do remoto.</param>
/// <param name="TodosOsProjetos">Ignora a marcação e percorre todos os projetos da lista.</param>
/// <param name="AutoStash">Guarda as pendências ao sair da branch e restaura ao voltar para ela.</param>
public sealed record OpcoesDeCheckout(string Branch, bool AutoStash = false, bool TodosOsProjetos = false)
{
    public bool SoOrigin => Branch.StartsWith("origin/", StringComparison.Ordinal) && Branch.Length > 7;

    public string Nome => SoOrigin ? Branch[7..] : Branch;
}

/// <param name="Trocou">Falso quando a troca falhou.</param>
public sealed record ResultadoDeCheckout(bool Trocou, TipoDeRef? Tipo = null)
{
    /// <summary>Pasta (worktree) em que a branch pedida já está aberta, quando o checkout foi pulado por isso.</summary>
    public WorktreeGit? AbertaEm { get; init; }
}

/// <summary>Branch local, depois origin, depois tag; se não acha ou falha, faz fetch e tenta de novo uma vez.</summary>
public sealed class CheckoutEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, AutoStash autoStash, AlinhamentoDeCheckout? alinhamento = null,
    GitAvancado? avancado = null)
    : OperacaoEmLote<OpcoesDeCheckout, ResultadoDeCheckout>(projetos, dialogos, progresso)
{
    public override string Id => "git.checkout";

    public override string Nome => "Checkout";

    readonly TagsDoOrigin _tags = new(git);

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeCheckout opcoes) =>
        opcoes.TodosOsProjetos ? ProjetosConhecidos.Todos : base.ProjetosAlvo(opcoes);

    protected override Erro? Validar(OpcoesDeCheckout opcoes, IReadOnlyList<Projeto> alvo) =>
        string.IsNullOrWhiteSpace(opcoes.Branch) ? new Erro(Mensagens.Ler("CheckoutInformeBranch")) : base.Validar(opcoes, alvo);

    protected override async Task<ResultadoDoProjeto<ResultadoDeCheckout>> ExecutarEmProjeto(Projeto projeto, OpcoesDeCheckout opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (await AbertaEmOutraPastaAsync(repo, opcoes, cancelar) is { } aberta)
            return ResultadoDoProjeto<ResultadoDeCheckout>.Aviso(Mensagens.Formatar("CheckoutAbertaEmWorktree", opcoes.Nome, BranchesAbertas.NomeDaPasta(aberta)),
                new ResultadoDeCheckout(false) { AbertaEm = aberta });
        var guardado = opcoes.AutoStash ? await autoStash.GuardarAsync(repo, opcoes.Nome, cancelar) : new PassoDeAutoStash(null, null);
        if (guardado.Falhou) return ResultadoDoProjeto<ResultadoDeCheckout>.Falha(guardado.Nota!);
        var resultado = await TrocarAsync(repo, projeto.Nome, opcoes, cancelar);

        var restaurado = resultado.Dados switch
        {
            { Trocou: true, Tipo: TipoDeRef.BranchLocal or TipoDeRef.BranchEmOrigin } when opcoes.AutoStash =>
                await autoStash.RestaurarAsync(repo, opcoes.Nome),
            { Trocou: false } when guardado is { Branch: { } branch, Hash: { } hash } =>
                await autoStash.RestaurarAsync(repo, branch, hash),
            _ => new PassoDeAutoStash(null, null),
        };
        return ComNotas(resultado, guardado, restaurado);
    }

    protected override Task<ConclusaoDoLote<ResultadoDeCheckout>> ConcluirAsync(
        OpcoesDeCheckout opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCheckout>> itens, bool interrompido, CancellationToken cancelar) =>
        alinhamento?.AplicarAsync(itens, interrompido, cancelar) ?? base.ConcluirAsync(opcoes, itens, interrompido, cancelar);

    async Task<ResultadoDoProjeto<ResultadoDeCheckout>> TrocarAsync(string repo, string nomeDoProjeto, OpcoesDeCheckout opcoes, CancellationToken cancelar)
    {
        var fezFetch = false;
        while (true)
        {
            var alvo = await ResolverAsync(repo, opcoes, cancelar);
            if (alvo is null && fezFetch)
                return ResultadoDoProjeto<ResultadoDeCheckout>.Falha(Mensagens.Formatar("CheckoutNaoExiste", opcoes.Nome), null, null) with { Dados = new(false) };

            if (alvo is not null)
            {
                // Tag que diverge do origin: pergunta qual usar em vez de ir em silêncio para o commit antigo.
                var decisao = alvo.Tipo == TipoDeRef.Tag ? await _tags.DecidirAsync(repo, nomeDoProjeto, opcoes.Nome, Dialogos, cancelar) : new(false, null);
                if (decisao.Erro is { } erroDaTag) return ResultadoDoProjeto<ResultadoDeCheckout>.Falha(erroDaTag, new(false));
                var troca = await git.ExecutarAsync(ComandoDeTroca(repo, opcoes.Nome, alvo), cancelar);
                if (troca.EhOk) return ComNota(Trocou(opcoes.Nome, alvo), decisao.Nota);
                if (fezFetch) return ResultadoDoProjeto<ResultadoDeCheckout>.Falha(new Erro(Mensagens.Ler("CheckoutFalhou"), troca.Erro.ToString(), Mensagens.Ler("CheckoutVerifique")), new(false));
            }

            await consultas.AtualizarRefsAsync(repo, cancelar);
            fezFetch = true;
        }
    }

    /// <summary>Antes de guardar stash ou trocar: a branch local pedida já aberta em outra worktree faz o git recusar o switch.</summary>
    async Task<WorktreeGit?> AbertaEmOutraPastaAsync(string repo, OpcoesDeCheckout opcoes, CancellationToken cancelar)
    {
        if (avancado is null || !await consultas.RefExisteAsync(repo, "refs/heads/" + opcoes.Nome, cancelar)) return null;
        return await BranchesAbertas.OndeEstaAbertaAsync(avancado, repo, opcoes.Nome, cancelar);
    }

    async Task<RefResolvida?> ResolverAsync(string repo, OpcoesDeCheckout opcoes, CancellationToken cancelar)
    {
        if (!opcoes.SoOrigin) return await consultas.ResolverCheckoutAsync(repo, opcoes.Nome, cancelar);
        if (!await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + opcoes.Nome, cancelar)) return null;

        // já existe a local: troca para ela
        return await consultas.RefExisteAsync(repo, "refs/heads/" + opcoes.Nome, cancelar)
            ? new(opcoes.Nome, TipoDeRef.BranchLocal)
            : new("origin/" + opcoes.Nome, TipoDeRef.BranchEmOrigin);
    }

    static GitArgs ComandoDeTroca(string repo, string nome, RefResolvida alvo) => alvo.Tipo switch
    {
        TipoDeRef.Tag => Git.Em(repo).Comando("checkout").Argumento(alvo.Ref),
        TipoDeRef.BranchLocal => Git.Em(repo).Comando("switch").Argumento(nome),
        _ => Git.Em(repo).Comando("switch").Opcao("-c").Argumento(nome).Opcao("--track").Argumento(alvo.Ref),
    };

    static ResultadoDoProjeto<ResultadoDeCheckout> Trocou(string nome, RefResolvida alvo) =>
        alvo.Tipo == TipoDeRef.Tag
            ? ResultadoDoProjeto<ResultadoDeCheckout>.Aviso(Mensagens.Formatar("CheckoutTagDetached", nome), new(true, alvo.Tipo))
            : ResultadoDoProjeto<ResultadoDeCheckout>.Ok(new(true, alvo.Tipo), $"{nome} ({alvo.Descricao})");

    static ResultadoDoProjeto<ResultadoDeCheckout> ComNota(ResultadoDoProjeto<ResultadoDeCheckout> resultado, string? nota) =>
        nota is null ? resultado : resultado with { Mensagem = $"{resultado.Mensagem}; {nota}" };

    static ResultadoDoProjeto<ResultadoDeCheckout> ComNotas(ResultadoDoProjeto<ResultadoDeCheckout> resultado, PassoDeAutoStash guardado, PassoDeAutoStash restaurado)
    {
        string[] notas = [.. new[] { guardado.Nota, restaurado.Nota }.OfType<string>()];
        if (notas.Length == 0) return resultado;

        var falhou = guardado.Falhou || restaurado.Falhou;
        return resultado with
        {
            Mensagem = string.Join("; ", notas.Prepend(resultado.Mensagem)),
            Situacao = falhou && resultado.Situacao == Situacao.Ok ? Situacao.Aviso : resultado.Situacao,
        };
    }
}
