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
                resultado[i] = new(estado, await LerVersaoAsync(estado.Projeto, ct));
            });
        return resultado;
    }

    internal async Task<string> LerVersaoAsync(Projeto projeto, CancellationToken cancelar = default)
    {
        if (projeto.FonteDaVersao is not { } fonte || !ArquivoDeVersao.Valido(fonte.Arquivo)) return "";
        var objeto = "HEAD:" + fonte.Arquivo.Replace('\\', '/');
        var comando = Git.Em(projeto.Caminho).Comando("cat-file");
        var tamanho = await git.ExecutarBrutoAsync(comando.Opcao("-s").Argumento(objeto), cancelar);
        if (!tamanho.Sucesso || !long.TryParse(tamanho.Texto, out var bytes) || bytes > 1024 * 1024) return "";
        var arquivo = await git.ExecutarBrutoAsync(comando.Argumento("blob").Argumento(objeto), cancelar);
        return arquivo.Sucesso ? ArquivoDeVersao.Ler(fonte, arquivo.Saida) : "";
    }
}
