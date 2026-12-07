using GitStation.Core.Estado;

namespace GitStation.Core.Operacoes.Diagnostico;

/// <summary>Resultado das operações de leitura: linhas prontas para mostrar, uma por item.</summary>
public sealed record LinhaDeConsulta(string Texto, string? Arquivo = null, string? Hash = null);

public sealed record ResultadoDeConsulta(IReadOnlyList<LinhaDeConsulta> Detalhes)
{
    public IReadOnlyList<string> Linhas => [.. Detalhes.Select(d => d.Texto)];
}

/// <param name="Fetch">Atualiza com o origin antes de comparar.</param>
/// <param name="MaximoDeCommits">Commits listados de cada lado, por projeto.</param>
public sealed record OpcoesDeDivergencia(bool Fetch = true, int MaximoDeCommits = 20);

/// <summary>Divergência da branch atual de cada projeto com o upstream: à frente (↑), atrás (↓) e os commits de cada lado. Só leitura.</summary>
public sealed class DivergenciaEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, LeitorDeEstado estados)
    : OperacaoEmLote<OpcoesDeDivergencia, ResultadoDeConsulta>(projetos, dialogos, progresso)
{
    public override string Id => "mais.divergencia";

    public override string Nome => Mensagens.Ler("DivergenciaNome");

    protected override async Task<ResultadoDoProjeto<ResultadoDeConsulta>> ExecutarEmProjeto(Projeto projeto, OpcoesDeDivergencia opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (opcoes.Fetch) await git.ExecutarBrutoAsync(Git.Em(repo).Comando("fetch").Opcao("--quiet").Argumento("origin").ComTimeout(ConsultasGit.TempoLongo), cancelar);

        var e = await estados.LerAsync(projeto, cancelar);
        if (e.Falha.Length > 0) return ResultadoDoProjeto<ResultadoDeConsulta>.Falha(e.Falha);
        if (e.Detached) return ResultadoDoProjeto<ResultadoDeConsulta>.Aviso(Mensagens.Ler("DivergenciaDetached"));
        if (!e.TemUpstream) return ResultadoDoProjeto<ResultadoDeConsulta>.Aviso(Mensagens.Formatar("DivergenciaSemUpstream", e.Branch));

        var linhas = new List<LinhaDeConsulta>();
        if (e.Ahead > 0) linhas.AddRange(await CommitsAsync(repo, "@{u}..HEAD", Mensagens.Ler("DivergenciaAFrente"), opcoes.MaximoDeCommits, cancelar));
        if (e.Behind > 0) linhas.AddRange(await CommitsAsync(repo, "HEAD..@{u}", Mensagens.Ler("DivergenciaAtras"), opcoes.MaximoDeCommits, cancelar));
        var resumo = $"{e.Branch}: ↑{e.Ahead} ↓{e.Behind}";
        var dados = new ResultadoDeConsulta([new(resumo), .. linhas]);
        return e.Ahead == 0 && e.Behind == 0
            ? ResultadoDoProjeto<ResultadoDeConsulta>.Ok(dados, Mensagens.Formatar("DivergenciaEmDia", e.Branch))
            : ResultadoDoProjeto<ResultadoDeConsulta>.Aviso(e.Behind > 0 && e.Ahead > 0 ? Mensagens.Formatar("DivergenciaDivergiu", resumo) : resumo, dados);
    }

    async Task<IReadOnlyList<LinhaDeConsulta>> CommitsAsync(string repo, string faixa, string rotulo, int maximo, CancellationToken cancelar)
    {
        var log = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("log").Opcao($"--max-count={maximo}").Opcao("--format=%H%x1f%h %an: %s").Argumento(faixa), cancelar);
        return [.. log.Linhas().Select(l => l.Split('\x1f', 2))
            .Where(p => p.Length == 2).Select(p => new LinhaDeConsulta($"   {rotulo}  {p[1]}", Hash: p[0]))];
    }
}
