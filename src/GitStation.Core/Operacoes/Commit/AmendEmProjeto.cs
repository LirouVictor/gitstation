using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;

namespace GitStation.Core.Operacoes.Commit;

/// <summary>Último commit lido ao abrir a tela de Commit; a execução recusa se o HEAD, a branch ou as remotas mudarem.</summary>
public sealed record PreviaDeAmend(Projeto Projeto, string Branch, string Head, string Mensagem, string Staging, IReadOnlyList<string> Remotas)
{
    public bool Publicado => Remotas.Count > 0;

    public string Resumo => $"{Head[..Math.Min(7, Head.Length)]} · {Mensagem.Split('\n', 2)[0].Trim()}";
}

/// <summary>Escopo de arquivos igual ao do commit: versionados da pasta (<c>add -u</c>), também os novos (<c>add -A</c>) ou só a staging.</summary>
public sealed record OpcoesDeAmend(PreviaDeAmend Previa, string Mensagem, bool IncluirNovos = false, bool SomenteStaging = false,
    bool Push = false, bool PublicarNova = false) : IComMensagemDeCommit
{
    public IReadOnlyDictionary<string, IReadOnlyList<ArquivoAlterado>>? Selecao { get; init; }

    public string MensagemDeCommit => Mensagem;

    public OpcoesDeCommit Escopo => new(Mensagem, IncluirNovos, SomenteStaging: SomenteStaging);
}

/// <summary>Amend do último commit de um projeto, aberto pela tela de Commit. Sem arquivos no escopo, corrige só a mensagem.</summary>
public sealed class AmendEmProjeto(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, EnvioParaOrigin envio)
    : OperacaoEmLote<OpcoesDeAmend, ResultadoDeCommit>(projetos, dialogos, progresso)
{
    public override string Id => "git.amend";
    public override string Nome => Mensagens.Ler("AmendNome");
    public override bool Destrutiva => true;
    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeAmend opcoes) => [opcoes.Previa.Projeto];

    public async Task<Resultado<PreviaDeAmend>> PrepararAsync(Projeto projeto, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return Resultado.Falha<PreviaDeAmend>(andamento);
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Resultado.Falha<PreviaDeAmend>(Mensagens.Ler("AmendFacaCheckout"));
        var head = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("-q").Argumento("HEAD"), cancelar);
        if (!head.Sucesso) return Resultado.Falha<PreviaDeAmend>(Mensagens.Ler("AmendSemCommits"));
        var log = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao("--format=%H%x00%B").Argumento("HEAD").Opcao("--"), cancelar);
        if (!log.EhOk) return Resultado.Falha<PreviaDeAmend>(log.Erro);
        var partes = log.Valor.Texto.Split('\0', 2);
        if (partes.Length != 2) return Resultado.Falha<PreviaDeAmend>(Mensagens.Ler("AmendNaoLeu"));
        var staging = await git.ExecutarAsync(Git.Em(repo).Comando("diff").Opcao("--cached").Opcao("--raw").Opcao("--no-renames")
            .Opcao("--no-abbrev").Opcao("-z").Argumento(partes[0]).Opcao("--"), cancelar);
        if (!staging.EhOk) return Resultado.Falha<PreviaDeAmend>(staging.Erro);
        var remotas = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--contains", partes[0])
            .Opcao("--format=%(refname:short)%09%(symref)").Argumento("refs/remotes"), cancelar);
        if (!remotas.EhOk) return Resultado.Falha<PreviaDeAmend>(remotas.Erro);
        return Resultado.Ok(new PreviaDeAmend(projeto, branch, partes[0], partes[1].TrimEnd(), staging.Valor.Texto,
            [.. remotas.Valor.Linhas().Select(l => l.Split('\t')).Where(p => p.Length == 1 || p[1].Length == 0).Select(p => p[0])]));
    }

    protected override Erro? Validar(OpcoesDeAmend opcoes, IReadOnlyList<Projeto> alvo) =>
        string.IsNullOrWhiteSpace(opcoes.Mensagem) ? new Erro(Mensagens.Ler("AmendInformeMensagem"))
        : opcoes is { SomenteStaging: true, IncluirNovos: true } ? new Erro(Mensagens.Ler("CommitUmEscopo"))
        : null;

    protected override async Task<Previa?> MontarPreviaAsync(OpcoesDeAmend opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var previa = opcoes.Previa;
        var arquivos = await ArquivosNoEscopoAsync(previa.Projeto.Caminho, opcoes, cancelar);
        var aviso = previa.Publicado ? Mensagens.Ler("AmendJaNoRemoto") : Mensagens.Ler("AmendRemotasConhecidas");
        return new(Nome, aviso, [Mensagens.Formatar("AmendPreviaCommit", previa.Projeto.Nome, previa.Branch, previa.Resumo),
            .. previa.Remotas,
            arquivos.Count == 0 ? Mensagens.Ler("AmendPreviaSoMensagem") : Mensagens.Formatar("AmendPreviaArquivos", Plural.De(arquivos.Count, "Arquivos")),
            .. arquivos.Select(a => a.Caminho)]);
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeCommit>> ExecutarEmProjeto(Projeto projeto, OpcoesDeAmend opcoes, CancellationToken cancelar)
    {
        var atual = await PrepararAsync(projeto, cancelar);
        if (!atual.EhOk) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(atual.Erro);
        var anterior = opcoes.Previa;
        // A staging só conta quando é ela que vai para o commit; nos outros escopos usamos a versão da pasta.
        if (atual.Valor.Branch != anterior.Branch || atual.Valor.Head != anterior.Head || !atual.Valor.Remotas.SequenceEqual(anterior.Remotas)
            || (opcoes.SomenteStaging && atual.Valor.Staging != anterior.Staging))
            return ResultadoDoProjeto<ResultadoDeCommit>.Falha(Mensagens.Ler("AmendMudou"));

        var arquivos = (await ArquivosNoEscopoAsync(projeto.Caminho, opcoes, cancelar)).Count;
        if (opcoes.Selecao is null && !opcoes.SomenteStaging && arquivos > 0)
        {
            var preparo = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("add").Opcao(opcoes.IncluirNovos ? "-A" : "-u"), cancelar);
            if (!preparo.EhOk) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(new Erro(Mensagens.Ler("CommitNaoPreparou"), preparo.Erro.ToString()));
        }

        var falha = await CommitEmLote.CommitarAsync(git, projeto.Caminho, opcoes.Mensagem, cancelar, amend: true,
            selecionados: opcoes.Selecao?.GetValueOrDefault(projeto.Caminho, []), staging: opcoes.SomenteStaging);
        if (falha is not null) return ResultadoDoProjeto<ResultadoDeCommit>.Falha(Mensagens.Formatar("CommitFalhou", falha), null, Mensagens.Ler("CommitHook"));

        var hash = (await git.ExecutarBrutoAsync(Git.Em(projeto.Caminho).Comando("rev-parse").Opcao("--short").Argumento("HEAD"), cancelar)).PrimeiraLinha().Trim();
        var texto = Mensagens.Formatar("AmendCorrigido", hash, anterior.Branch,
            arquivos == 0 ? Mensagens.Ler("AmendSoMensagem") : Plural.De(arquivos, "Arquivos"));
        var resultado = new ResultadoDeCommit(hash, arquivos, false);
        if (!opcoes.Push) return ResultadoDoProjeto<ResultadoDeCommit>.Ok(resultado, texto);
        // Commit que já estava no remoto só sobe com force-with-lease, que tem prévia própria no Push.
        if (anterior.Publicado) return ResultadoDoProjeto<ResultadoDeCommit>.Aviso(Mensagens.Formatar("AmendPushPublicado", texto), resultado);
        return await CommitEmLote.EnviarAsync(envio, projeto.Caminho, anterior.Branch, resultado, texto, opcoes.PublicarNova, cancelar);
    }

    protected override Task<ConclusaoDoLote<ResultadoDeCommit>> ConcluirAsync(
        OpcoesDeAmend opcoes, IReadOnlyList<ItemDoLote<ResultadoDeCommit>> itens, bool interrompido, CancellationToken cancelar) =>
        Task.FromResult(new ConclusaoDoLote<ResultadoDeCommit>
        {
            Observacoes = opcoes.Push ? [] : [new(Mensagens.Ler(opcoes.Previa.Publicado ? "AmendUsePushForcado" : "CommitSoNesteComputador"))],
        });

    async Task<IReadOnlyList<ArquivoAlterado>> ArquivosNoEscopoAsync(string repo, OpcoesDeAmend opcoes, CancellationToken cancelar) =>
        opcoes.Selecao?.GetValueOrDefault(repo, []) ?? [.. (await new ServicoDiff(git).ListarAsync(repo, cancelar)).ValorOu([]).Where(opcoes.Escopo.Inclui)];
}
