namespace GitStation.Core.Estado;

/// <summary>O commit do HEAD de um projeto, para a coluna "Último commit" da grade (opção Linhas detalhadas).</summary>
public sealed record UltimoCommit(string Hash, string Autor, DateTimeOffset Data, string Assunto)
{
    /// <summary>Campos separados por US (0x1f): o assunto pode ter qualquer outro caractere.</summary>
    public const string Formato = "%H%x1f%an%x1f%ct%x1f%s";

    /// <summary>Lê a saída de <c>git log -1 --format=<see cref="Formato"/></c>; nulo se ela não tem os quatro campos.</summary>
    public static UltimoCommit? Ler(string saida)
    {
        var partes = saida.TrimEnd('\r', '\n').Split('\u001f');
        if (partes.Length < 4 || partes[0].Length == 0 || !long.TryParse(partes[2], out var segundos)) return null;
        // Um assunto com 0x1f (raro, mas possível) não perde o resto.
        var assunto = string.Join('\u001f', partes[3..]);
        return new(partes[0], partes[1], DateTimeOffset.FromUnixTimeSeconds(segundos), assunto);
    }
}

public interface ILeitorDeUltimoCommit
{
    /// <summary>Último commit de cada projeto, pelo caminho; projeto sem commit ou com falha fica de fora.</summary>
    Task<IReadOnlyDictionary<string, UltimoCommit>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default);
}

/// <summary>Um <c>git log -1</c> por projeto, em paralelo e fora da thread da tela (como a leitura da situação).</summary>
public sealed class LeitorDeUltimoCommit(IGit git) : ILeitorDeUltimoCommit
{
    public async Task<IReadOnlyDictionary<string, UltimoCommit>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var lidos = new System.Collections.Concurrent.ConcurrentDictionary<string, UltimoCommit>(StringComparer.OrdinalIgnoreCase);
        await Parallel.ForEachAsync(projetos, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = cancelar }, async (projeto, ct) =>
        {
            if (await LerAsync(projeto.Caminho, ct) is { } commit) lidos[projeto.Caminho] = commit;
        });
        return lidos;
    }

    public async Task<UltimoCommit?> LerAsync(string repo, CancellationToken cancelar = default)
    {
        if (!Directory.Exists(repo)) return null;
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao("--no-show-signature").Opcao("--format=" + UltimoCommit.Formato), cancelar);
        return saida.Sucesso ? UltimoCommit.Ler(saida.Texto) : null;
    }
}
