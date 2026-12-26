using GitStation.Core.Historico;

namespace GitStation.Core.Diff;

/// <summary>Diff de revisões: commit, dois estados, intervalo inclusivo e stash.</summary>
public sealed partial class ServicoDiff
{
    public async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarRevisoesAsync(
        string repo, RevisoesDoDiff revisoes, CancellationToken cancelar = default)
    {
        if (revisoes.Stash) return await ListarStashAsync(git, repo, revisoes.Depois, cancelar);
        var baseDoDiff = await BaseAsync(repo, revisoes, cancelar);
        if (!baseDoDiff.EhOk) return Resultado.Falha<IReadOnlyList<ArquivoAlterado>>(baseDoDiff.Erro);
        var antes = baseDoDiff.Valor;
        var args = antes is null ? CompararCommit(repo) : Git.Em(repo).Comando("diff");
        args = args.Opcao("--no-renames").Opcao("-z");
        var revisoesGit = antes is null ? new[] { revisoes.Depois } : [antes, revisoes.Depois];
        return await ListarComContagensAsync(git, args, revisoesGit, stash: false, cancelar);
    }

    /// <summary>Lado esquerdo do diff de revisões. Nulo: compara <see cref="RevisoesDoDiff.Depois"/> com o primeiro pai.</summary>
    async Task<Resultado<string?>> BaseAsync(string repo, RevisoesDoDiff revisoes, CancellationToken cancelar)
    {
        if (!revisoes.IncluirAntes) return Resultado.Ok(revisoes.Antes);
        return (await PrepararIntervaloAsync(repo, revisoes, cancelar)).Mapear(r => r.BaseDoIntervalo);
    }

    public Task<Resultado<RevisoesDoDiff>> PrepararIntervaloAsync(string repo, RevisoesDoDiff revisoes, CancellationToken cancelar = default) =>
        PrepararIntervaloAsync(git, repo, revisoes, cancelar);

    internal static async Task<Resultado<RevisoesDoDiff>> PrepararIntervaloAsync(IGit git, string repo, RevisoesDoDiff revisoes, CancellationToken cancelar)
    {
        if (revisoes is not { Antes: { } antes, Stash: false })
            return Resultado.Falha<RevisoesDoDiff>(Mensagens.Ler("DiffSelecioneDois"));
        if (revisoes.BaseDoIntervalo is not null) return Resultado.Ok(revisoes);

        var ancestral = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("merge-base").Opcao("--is-ancestor").Opcao("--end-of-options")
            .Argumento(antes).Argumento(revisoes.Depois), cancelar);
        if (!ancestral.Sucesso)
            return Resultado.Falha<RevisoesDoDiff>(Mensagens.Ler("DiffNaoAncestral"),
                Mensagens.Ler("DiffCloneRaso"), Mensagens.Ler("DiffUseEstados"));

        // O commit bruto preserva o cabeçalho parent mesmo se o Git tratar a revisão como limite de um clone raso.
        var commit = await git.ExecutarAsync(Git.Em(repo).Comando("cat-file").Opcao("-p").Opcao("--end-of-options")
            .Argumento(antes + "^{commit}"), cancelar);
        if (!commit.EhOk) return Resultado.Falha<RevisoesDoDiff>(commit.Erro);
        var pai = commit.Valor.Texto.Split('\n').TakeWhile(l => l.TrimEnd('\r').Length > 0)
            .FirstOrDefault(l => l.StartsWith("parent ", StringComparison.Ordinal))?[7..].TrimEnd('\r');
        if (pai is null)
        {
            var arvore = commit.Valor.PrimeiraLinha().Length == "tree ".Length + 64 ? ArvoreVaziaSha256 : ArvoreVaziaSha1;
            return Resultado.Ok(revisoes with { IncluirAntes = true, BaseDoIntervalo = arvore });
        }

        var baseDoIntervalo = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options")
            .Argumento(pai + "^{commit}"), cancelar);
        return baseDoIntervalo.EhOk
            ? Resultado.Ok(revisoes with { IncluirAntes = true, BaseDoIntervalo = baseDoIntervalo.Valor.PrimeiraLinha().Trim() })
            : Resultado.Falha<RevisoesDoDiff>(Mensagens.Ler("DiffPaiAusente"),
                Mensagens.Ler("DiffCloneRasoIntervalo"), Mensagens.Ler("DiffUseEstados"));
    }

    // A árvore vazia o git conhece sem que exista no repositório: é a base quando o commit mais antigo é o raiz.
    const string ArvoreVaziaSha1 = "4b825dc642cb6eb9a060e54bf8d69288fbee4904";
    const string ArvoreVaziaSha256 = "6ef19b41225c5369f1c104d45d8d85efa9b057b53b14b4b9b939dd74decc5321";

    internal static bool EhArvoreVazia(string? objeto) => objeto is ArvoreVaziaSha1 or ArvoreVaziaSha256;

    internal static GitArgs CompararCommit(string repo) => Git.Em(repo).Comando("show").Opcao("--format=")
        .Opcao("--root").Opcao("--diff-merges=first-parent");

    public static async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarStashAsync(
        IGit git, string repo, string hash, CancellationToken cancelar = default)
    {
        var args = Git.Em(repo).Comando("stash").Argumento("show").Opcao("--include-untracked")
            .Opcao("--no-renames").Opcao("-z");
        return await ListarComContagensAsync(git, args, [hash], stash: true, cancelar);
    }

    static IEnumerable<ArquivoAlterado> LerArquivosDasRevisoes(string texto)
    {
        var campos = texto.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i < campos.Length; i += 2)
        {
            var tipo = campos[i - 1].Trim() switch
            {
                "A" => TipoAlteracao.Adicionado,
                "D" => TipoAlteracao.Excluido,
                _ => TipoAlteracao.Modificado,
            };
            yield return new ArquivoAlterado(campos[i], tipo);
        }
    }

    public async Task<Resultado<ModeloDiff>> MontarRevisoesAsync(
        string repo, ArquivoAlterado arquivo, RevisoesDoDiff revisoes, CancellationToken cancelar = default)
    {
        var baseDoDiff = await BaseAsync(repo, revisoes, cancelar);
        if (!baseDoDiff.EhOk) return Resultado.Falha<ModeloDiff>(baseDoDiff.Erro);
        var destino = await FixarRevisaoAsync(repo, revisoes.Depois, cancelar);
        if (!destino.EhOk) return Resultado.Falha<ModeloDiff>(destino.Erro);
        var origem = baseDoDiff.Valor is { } baseExplicita && arquivo.Tipo != TipoAlteracao.Adicionado
            ? await FixarRevisaoAsync(repo, baseExplicita, cancelar) : Resultado.Ok(destino.Valor + "^1");
        if (!origem.EhOk) return Resultado.Falha<ModeloDiff>(origem.Erro);
        var objetoAntes = arquivo.Tipo == TipoAlteracao.Adicionado ? null : $"{origem.Valor}:{arquivo.Antigo ?? arquivo.Caminho}";
        var objetoDepois = arquivo.Tipo == TipoAlteracao.Excluido ? null : $"{destino.Valor}:{arquivo.Caminho}";
        var tamanho = await MedirRevisoesAsync(repo, objetoAntes, objetoDepois, cancelar);
        if (tamanho == TamanhoDasRevisoes.Excede) return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.MuitoGrande));

        var (antes, depois) = await LerRevisoesAsync(repo, objetoAntes, objetoDepois, tamanho, cancelar);
        var revisaoDireita = destino.Valor;
        if (revisoes.Stash && arquivo.Tipo == TipoAlteracao.Adicionado && depois is { EhOk: false })
        {
            revisaoDireita += "^3";
            var objetoDoStash = $"{revisaoDireita}:{arquivo.Caminho}";
            if (await MedirRevisoesAsync(repo, null, objetoDoStash, cancelar) == TamanhoDasRevisoes.Excede)
                return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.MuitoGrande));
            depois = await LerObjetoAsync(repo, objetoDoStash, cancelar);
        }
        if (antes is { EhOk: false }) return Resultado.Falha<ModeloDiff>(antes.Erro);
        if (depois is { EhOk: false }) return Resultado.Falha<ModeloDiff>(depois.Erro);
        return (await MontarConteudoAsync(antes?.Valor, depois?.Valor, cancelar)).Mapear(m => m with
        {
            RevisaoEsquerda = m.Esquerda is null ? null : origem.Valor,
            RevisaoDireita = m.Direita is null ? null : revisaoDireita,
        });
    }

    Task<Resultado<string>> FixarRevisaoAsync(string repo, string revisao, CancellationToken cancelar) =>
        (revisao.Length is 40 or 64) && revisao.All(Uri.IsHexDigit)
            ? Task.FromResult(Resultado.Ok(revisao)) : new ExploradorGit(git).ResolverComCancelamentoAsync(repo, revisao, cancelar);
}
