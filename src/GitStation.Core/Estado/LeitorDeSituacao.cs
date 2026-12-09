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
}

/// <summary>Leitura local e em paralelo (sem fetch).</summary>
public sealed class LeitorDeSituacao(LeitorDeEstado estados, IGit git) : ILeitorDeSituacao
{
    public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default) =>
        LerTodosAsync(projetos, new Dictionary<string, SituacaoDoProjeto>(), cancelar);

    public async Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos,
        IReadOnlyDictionary<string, SituacaoDoProjeto> anteriores, CancellationToken cancelar = default)
    {
        var lidos = await estados.LerTodosAsync(projetos, cancelar);
        var resultado = new SituacaoDoProjeto[lidos.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, lidos.Count),
            new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = cancelar }, async (i, ct) =>
            {
                var estado = lidos[i];
                var versao = estado.Oid.Length == 0 ? ""
                    : anteriores.TryGetValue(estado.Projeto.Caminho, out var anterior) && anterior.Versao.Length > 0
                        && anterior.Estado.Oid == estado.Oid && anterior.Projeto.FonteDaVersao == estado.Projeto.FonteDaVersao
                        ? anterior.Versao : await ArquivoDeVersao.LerDaRevisaoAsync(git, estado.Projeto, estado.Oid, ct);
                resultado[i] = new(estado, versao);
            });
        return resultado;
    }

}
