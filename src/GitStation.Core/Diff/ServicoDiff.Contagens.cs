namespace GitStation.Core.Diff;

public sealed record ContagemDeLinhas(int Adicionadas, int Removidas);

public sealed partial class ServicoDiff
{
    static readonly ContagemDeLinhas _semMudancas = new(0, 0);

    static async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarComContagensAsync(
        IGit git, GitArgs args, string[] revisoes, bool stash, CancellationToken cancelar)
    {
        GitArgs ComRevisoes(string formato)
        {
            var comando = args.Opcao(formato);
            if (!stash) comando = comando.Opcao("--end-of-options");
            foreach (var revisao in revisoes) comando = comando.Argumento(revisao);
            return stash ? comando : comando.Opcao("--");
        }

        var estados = git.ExecutarAsync(ComRevisoes("--name-status"), cancelar);
        var numeros = LerContagensAsync(git, ComRevisoes("--numstat"), cancelar);
        await Task.WhenAll(estados, numeros);
        var contagens = await numeros;
        return (await estados).Mapear<IReadOnlyList<ArquivoAlterado>>(s => OrdenarPorPasta(
            LerArquivosDasRevisoes(s.Texto).Select(a => a with { Linhas = contagens?.GetValueOrDefault(a.Caminho) })));
    }

    internal async Task<IReadOnlyList<ArquivoAlterado>> ListarPreviaDeCommitAsync(string repo, CancellationToken cancelar)
    {
        var estado = await ListarAsync(repo, cancelar);
        if (!estado.EhOk || estado.Valor.Count == 0) return [];
        var todas = IncluirContagensAsync(repo, estado.Valor, EscopoDoDiff.Todas, cancelar);
        var staging = estado.Valor.Any(a => a.EstaEmStaging)
            ? LerContagensLocaisAsync(repo, EscopoDoDiff.Staging, cancelar)
            : Task.FromResult<Dictionary<string, ContagemDeLinhas?>?>(null);
        await Task.WhenAll(todas, staging);
        var noIndice = await staging;
        return [.. (await todas).Select(a => a with { LinhasEmStaging = noIndice?.GetValueOrDefault(a.Caminho, _semMudancas) })];
    }

    public async Task<IReadOnlyList<ArquivoAlterado>> IncluirContagensAsync(
        string repo, IReadOnlyList<ArquivoAlterado> arquivos, EscopoDoDiff escopo, CancellationToken cancelar = default)
    {
        if (arquivos.Count == 0) return arquivos;
        var contagens = arquivos.Any(a => a.Tipo != TipoAlteracao.Novo)
            ? await LerContagensLocaisAsync(repo, escopo, cancelar) : null;
        var resultado = new List<ArquivoAlterado>(arquivos.Count);
        foreach (var arquivo in arquivos)
        {
            cancelar.ThrowIfCancellationRequested();
            var linhas = arquivo.Tipo == TipoAlteracao.Novo
                ? await ContarArquivoNovoAsync(repo, arquivo.Caminho, cancelar)
                : contagens?.GetValueOrDefault(arquivo.Caminho, _semMudancas);
            resultado.Add(arquivo with { Linhas = linhas });
        }
        return resultado;
    }

    async Task<Dictionary<string, ContagemDeLinhas?>?> LerContagensLocaisAsync(
        string repo, EscopoDoDiff escopo, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("diff").Opcao("--numstat").Opcao("-z")
            .Opcao("--find-renames").Opcao("--no-ext-diff").Opcao("--no-textconv");
        if (escopo == EscopoDoDiff.Staging)
            return await LerContagensAsync(git, args.Opcao("--cached").Opcao("--"), cancelar);
        if (escopo == EscopoDoDiff.AreaDeTrabalho)
            return await LerContagensAsync(git, args.Opcao("--ours").Opcao("--"), cancelar);

        var head = await LerContagensAsync(git, args.Argumento("HEAD").Opcao("--"), cancelar);
        if (head is not null || cancelar.IsCancellationRequested) return head;

        // Antes do primeiro commit, a comparação ainda inclui as alterações que estão apenas no índice.
        return await LerContagensAsync(git, args.Argumento(ArvoreVaziaSha1).Opcao("--"), cancelar)
            ?? await LerContagensAsync(git, args.Argumento(ArvoreVaziaSha256).Opcao("--"), cancelar);
    }

    static async Task<Dictionary<string, ContagemDeLinhas?>?> LerContagensAsync(IGit git, GitArgs args, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return null;
        var contagens = new Dictionary<string, ContagemDeLinhas?>(StringComparer.Ordinal);
        foreach (var (caminho, _, adicoes, remocoes) in Numstat.Ler(saida.Texto))
            contagens[caminho] = adicoes is { } mais && remocoes is { } menos ? new(mais, menos) : null;
        return contagens;
    }

    static async Task<ContagemDeLinhas?> ContarArquivoNovoAsync(string repo, string nome, CancellationToken cancelar)
    {
        var caminho = ValidarCaminhoNovo(repo, nome);
        if (!caminho.EhOk) return null;
        try
        {
            using var leitura = new FileStream(caminho.Valor, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
            var tamanho = leitura.Length;
            if (tamanho > LimiteDeBytes) return null;
            var bytes = new byte[tamanho];
            await leitura.ReadExactlyAsync(bytes, cancelar);
            if (Codificacoes.Binario(bytes) || ImagemRaster(bytes)) return null;
            var linhas = 0;
            foreach (var b in bytes)
                if (b == '\n') linhas++;
            if (bytes.Length > 0 && bytes[^1] != '\n') linhas++;
            return new(linhas, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
