using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Estado;

/// <param name="Alteracoes">Só arquivos versionados.</param>
/// <param name="NaoVersionados">Arquivos novos (<c>??</c>), contados à parte.</param>
/// <param name="Operacao">Rebase, cherry-pick ou merge pela metade; vazio se não há.</param>
/// <param name="Falha">Por que o estado não pôde ser lido; vazio se pôde.</param>
public sealed record EstadoDoProjeto(Projeto Projeto)
{
    public string Branch { get; init; } = "";

    public string Head { get; init; } = "";

    public string Oid { get; init; } = "";

    public bool Detached { get; init; }

    public int Conflitos { get; init; }

    public int Alteracoes { get; init; }

    public int NaoVersionados { get; init; }

    public string Operacao { get; init; } = "";

    public string Upstream { get; init; } = "";

    public bool TemUpstream { get; init; }

    public int Ahead { get; init; }

    public int Behind { get; init; }

    public string Falha { get; init; } = "";

    /// <summary>Stashes guardados; nulo se não há nenhum.</summary>
    public StashesDoProjeto? Stashes { get; init; }

    /// <summary>Branches locais com upstream apagado e backups antigos; nulo se não deu para contar.</summary>
    public BranchesSobrando? ParaLimpar { get; init; }
}

/// <summary>Lê o que a grade mostra de cada projeto.</summary>
/// <param name="regras">As protegidas não entram na contagem de branches para limpar (a limpeza também as ignora).</param>
public sealed class LeitorDeEstado(IGit git, IRegrasDeProtecao? regras = null)
{
    internal const int Paralelismo = 6;

    public async Task<EstadoDoProjeto> LerAsync(Projeto projeto, CancellationToken cancelar = default)
    {
        if (!ConsultasGit.EhRepositorio(projeto.Caminho)) return new(projeto) { Falha = Mensagens.Ler("EstadoPastaNaoEncontrada") };

        var saida = await git.ExecutarBrutoAsync(Git.Em(projeto.Caminho).Comando("status").Opcao("--porcelain=v2").Opcao("--branch"), cancelar);
        if (!saida.Sucesso) return new(projeto) { Falha = Mensagens.Ler("EstadoNaoLeuStatus") };

        var s = StatusPorcelainV2.Interpretar(saida.Texto);
        return new EstadoDoProjeto(projeto)
        {
            Branch = s.Branch,
            Detached = s.Detached,
            Head = s.Head,
            Oid = s.Oid,
            NaoVersionados = s.NaoVersionados,
            Conflitos = s.Conflitos,
            Alteracoes = s.Alteracoes,
            Operacao = OperacaoEmAndamento.Detectar(projeto.Caminho),
            Stashes = StashesGuardados.Ler(projeto.Caminho),
            ParaLimpar = BranchesParaLimpar.Contar(projeto.Caminho, DateTimeOffset.Now, regras is null ? null : regras.Protegida),
            TemUpstream = s.TemUpstream,
            Upstream = s.Upstream,
            Ahead = s.Ahead,
            Behind = s.Behind,
        };
    }

    /// <summary>Em paralelo, na ordem recebida; erro em um projeto vira <c>Falha</c> daquele projeto.</summary>
    public async Task<IReadOnlyList<EstadoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var estados = new EstadoDoProjeto[projetos.Count];
        var opcoes = new ParallelOptions { MaxDegreeOfParallelism = Paralelismo, CancellationToken = cancelar };
        await Parallel.ForEachAsync(Enumerable.Range(0, projetos.Count), opcoes, async (i, c) => estados[i] = await LerOuFalhaAsync(projetos[i], c));
        return estados;
    }

    /// <summary>Como <see cref="LerAsync"/>, com o erro do projeto virando <c>Falha</c>.</summary>
    internal async Task<EstadoDoProjeto> LerOuFalhaAsync(Projeto projeto, CancellationToken cancelar)
    {
        try
        {
            return await LerAsync(projeto, cancelar);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(projeto) { Falha = ex.Message };
        }
    }
}
