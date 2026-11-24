namespace Menage.Core.Estado;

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
public sealed class LeitorDeSituacao(LeitorDeEstado estados) : ILeitorDeSituacao
{
    public async Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var lidos = await estados.LerTodosAsync(projetos, cancelar);
        return [.. lidos.Select(e => new SituacaoDoProjeto(e, ""))];
    }
}
