namespace GitStation.Core.Estado;

/// <summary>Estado Git de uma linha da grade.</summary>
public sealed record SituacaoDoProjeto(EstadoDoProjeto Estado, string Versao)
{
    public Projeto Projeto => Estado.Projeto;
}

public interface ILeitorDeSituacao
{
    Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default);

    Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, CancellationToken cancelar = default) =>
        LerTodosAsync(projetos, cancelar);

    /// <summary>
    /// Como o anterior, avisando <paramref name="lido"/> de cada projeto assim que ele termina, da thread que o leu e na ordem em
    /// que terminam. O resultado continua completo e na ordem recebida; quem não sabe avisar só devolve o resultado.
    /// </summary>
    Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, IProgress<SituacaoDoProjeto> lido, CancellationToken cancelar = default) =>
        LerTodosAsync(projetos, anteriores, cancelar);
}

/// <summary>Leitura local e em paralelo (sem fetch).</summary>
public sealed class LeitorDeSituacao(LeitorDeEstado estados, IGit git) : ILeitorDeSituacao
{
    public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default) =>
        LerAsync(projetos, new Dictionary<string, SituacaoDoProjeto>(), null, cancelar);

    public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, CancellationToken cancelar = default) =>
        LerAsync(projetos, anteriores, null, cancelar);

    public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, IProgress<SituacaoDoProjeto> lido, CancellationToken cancelar = default) =>
        LerAsync(projetos, anteriores, lido, cancelar);

    // Cada projeto lê o status e logo a versão, sem esperar o status dos outros: no máximo os mesmos 6 processos git de antes, e
    // quem termina já pode aparecer na grade.
    async Task<IReadOnlyList<SituacaoDoProjeto>> LerAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, IProgress<SituacaoDoProjeto>? lido, CancellationToken cancelar)
    {
        var resultado = new SituacaoDoProjeto[projetos.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, projetos.Count),
            new ParallelOptions { MaxDegreeOfParallelism = LeitorDeEstado.Paralelismo, CancellationToken = cancelar }, async (i, ct) =>
            {
                var estado = await estados.LerOuFalhaAsync(projetos[i], ct);
                var versao = estado.Oid.Length == 0 ? ""
                    : anteriores.TryGetValue(estado.Projeto.Caminho, out var anterior) && anterior.Versao.Length > 0
                        && anterior.Estado.Oid == estado.Oid && anterior.Projeto.FonteDaVersao == estado.Projeto.FonteDaVersao
                        ? anterior.Versao : await ArquivoDeVersao.LerDaRevisaoAsync(git, estado.Projeto, estado.Oid, ct);
                resultado[i] = new(estado, versao);
                lido?.Report(resultado[i]);
            });
        return resultado;
    }
}
