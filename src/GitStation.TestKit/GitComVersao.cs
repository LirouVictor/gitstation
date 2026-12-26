using GitStation.Core.Repos;

namespace GitStation.TestKit;

/// <summary>Git real que responde a <c>--version</c> com o que o teste definir (nulo: git não encontrado) e guarda o que foi pedido.</summary>
public sealed class GitComVersao(IGit git, string? linha) : IGit
{
    public string? Linha { get; set; } = linha;

    public List<GitArgs> Comandos { get; } = [];

    public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
    {
        lock (Comandos) Comandos.Add(args);
        return args.Argumentos is ["--version"] ? Task.FromResult(Versao()) : git.ExecutarBrutoAsync(args, cancelar);
    }

    public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
    {
        lock (Comandos) Comandos.Add(args);
        return args.Argumentos is ["--version"] ? Resultado.Ok(Versao()) : await git.ExecutarAsync(args, cancelar);
    }

    SaidaProcesso Versao() => Linha is null ? SaidaProcesso.NaoIniciou("git não encontrado") : RunnerFalso.Saida(0, Linha + "\n");
}
