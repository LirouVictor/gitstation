using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Operacoes.Commit;

public sealed record PreviaDeAmend(Projeto Projeto, string Branch, string Head, string Mensagem, string Staging, IReadOnlyList<string> Remotas)
{
    public IReadOnlyList<string> ArquivosEmStaging => [.. Staging.Split('\0').Where((_, i) => i % 2 != 0)];
}

public sealed record OpcoesDeAmend(PreviaDeAmend Previa, string Mensagem) : IComMensagemDeCommit
{
    public string MensagemDeCommit => Mensagem;
}

public sealed class AmendEmProjeto(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas)
    : OperacaoEmLote<OpcoesDeAmend, string>(projetos, dialogos, progresso)
{
    public override string Id => "git.amend";
    public override string Nome => "Corrigir último commit";
    public override bool Destrutiva => true;
    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeAmend opcoes) => [opcoes.Previa.Projeto];

    public async Task<Resultado<PreviaDeAmend>> PrepararAsync(Projeto projeto, CancellationToken cancelar = default)
    {
        var repo = projeto.Caminho;
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return Resultado.Falha<PreviaDeAmend>(andamento);
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Resultado.Falha<PreviaDeAmend>("Faça checkout de uma branch antes de corrigir o commit.");
        var log = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao("--format=%H%x00%B").Argumento("HEAD").Opcao("--"), cancelar);
        if (!log.EhOk) return Resultado.Falha<PreviaDeAmend>(log.Erro);
        var partes = log.Valor.Texto.Split('\0', 2);
        if (partes.Length != 2) return Resultado.Falha<PreviaDeAmend>("Não foi possível ler o último commit.");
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
        string.IsNullOrWhiteSpace(opcoes.Mensagem) ? new Erro("Informe a mensagem do commit.") : null;

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDeAmend opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var previa = opcoes.Previa;
        var aviso = previa.Remotas.Count == 0 ? "A confirmação usa as referências remotas conhecidas localmente."
            : "O commit já aparece em branches remotas. Corrigi-lo reescreve a branch local e um novo push pode exigir force-with-lease.";
        return Task.FromResult<Previa?>(new(Nome, aviso, [previa.Projeto.Nome, previa.Branch, previa.Head,
            .. previa.Remotas, .. previa.ArquivosEmStaging]));
    }

    protected override async Task<ResultadoDoProjeto<string>> ExecutarEmProjeto(Projeto projeto, OpcoesDeAmend opcoes, CancellationToken cancelar)
    {
        var atual = await PrepararAsync(projeto, cancelar);
        if (!atual.EhOk) return ResultadoDoProjeto<string>.Falha(atual.Erro);
        var anterior = opcoes.Previa;
        if (atual.Valor.Branch != anterior.Branch || atual.Valor.Head != anterior.Head ||
            atual.Valor.Staging != anterior.Staging || !atual.Valor.Remotas.SequenceEqual(anterior.Remotas))
            return ResultadoDoProjeto<string>.Falha("O commit, a branch, a staging ou as referências remotas mudaram. Abra a correção novamente.");

        var falha = await CommitEmLote.CommitarAsync(git, projeto.Caminho, opcoes.Mensagem, cancelar, amend: true);
        return falha is null ? ResultadoDoProjeto<string>.Ok(anterior.Head, "Último commit corrigido localmente.")
            : ResultadoDoProjeto<string>.Falha(falha);
    }
}
