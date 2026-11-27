namespace GitStation.Core.Estado;

/// <summary>Estado Git de uma linha da grade.</summary>
public sealed record SituacaoDoProjeto(EstadoDoProjeto Estado, string Versao)
{
    public Projeto Projeto => Estado.Projeto;
}

public interface ILeitorDeSituacao
{
    Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default);
}

/// <summary>Leitura local e em paralelo (sem fetch).</summary>
public sealed class LeitorDeSituacao(LeitorDeEstado estados, IGit git) : ILeitorDeSituacao
{
    public async Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var lidos = await estados.LerTodosAsync(projetos, cancelar);
        var resultado = new SituacaoDoProjeto[lidos.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, lidos.Count),
            new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = cancelar }, async (i, ct) =>
            {
                var estado = lidos[i];
                resultado[i] = new(estado, await ArquivoDeVersao.LerDoHeadAsync(git, estado.Projeto, ct));
            });
        return resultado;
    }

}
