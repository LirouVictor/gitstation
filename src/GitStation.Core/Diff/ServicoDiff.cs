using GitStation.Core.Historico;

namespace GitStation.Core.Diff;

/// <summary>Revisões do diff. Quando Antes é informado, compara os dois estados por padrão.</summary>
/// <param name="IncluirAntes">
/// Intervalo de commits: o diff parte do primeiro pai de <paramref name="Antes"/> (árvore vazia se ele for o commit raiz),
/// para que as mudanças do próprio commit mais antigo também entrem. Sem ele, o diff é de <paramref name="Antes"/> até <paramref name="Depois"/>.
/// </param>
public sealed record RevisoesDoDiff(string Depois, string? Antes = null, bool Stash = false, bool IncluirAntes = false)
{
    internal string? BaseDoIntervalo { get; init; }
}

public enum EscopoDoDiff { Todas, Staging, AreaDeTrabalho }

public sealed partial class ServicoDiff(IGit git)
{
    const long LimiteDeBytes = 32L * 1024 * 1024;

    readonly ConstrutorDiff _construtor = new();
    int _comparacoes;

    /// <summary>Quantas vezes este serviço comparou dois conteúdos (os testes conferem que conferir a prévia não compara de novo).</summary>
    internal int Comparacoes => Volatile.Read(ref _comparacoes);

    Task<Resultado<byte[]>> LerObjetoAsync(string repo, string objeto, CancellationToken cancelar) =>
        LerBlobAsync(Git.Em(repo).Comando("cat-file").Argumento("blob").Argumento(objeto), cancelar);

    async Task<Resultado<byte[]>> LerBlobAsync(GitArgs args, CancellationToken cancelar) =>
        (await git.ExecutarAsync(args, cancelar)).Mapear(s => s.Saida);

    public Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarAsync(string repo, CancellationToken cancelar = default) =>
        ListarEstadoAsync(repo, null, cancelar);

    // conferir: arquivos rastreados que recebem a assinatura com o hash do conteúdo; nulo confere todos.
    async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarEstadoAsync(string repo, Func<string, bool>? conferir, CancellationToken cancelar)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain=v2").Opcao("--branch").Opcao("--no-ahead-behind").Opcao("-z").Opcao("-uall"), cancelar);
        if (!saida.EhOk) return Resultado.Falha<IReadOnlyList<ArquivoAlterado>>(saida.Erro);
        var registros = saida.Valor.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var referencia = string.Join('\n', registros.TakeWhile(r => r.StartsWith('#')));
        var arquivos = new List<ArquivoAlterado>();
        for (var i = 0; i < registros.Length; i++)
        {
            var registro = registros[i];
            if (registro[0] == '#') continue;
            var campos = registro.Split(' ', registro[0] switch { '1' => 9, '2' => 10, 'u' => 11, _ => 2 });
            var codigo = registro[0] == '?' ? "??" : campos[1].Replace('.', ' ');
            var nome = campos[^1];
            var antigo = registro[0] == '2' ? registros[++i] : null;
            var tipo = ArquivoAlterado.Classificar(codigo);
            var arquivo = new ArquivoAlterado(nome, tipo, tipo == TipoAlteracao.Renomeado ? antigo : null, codigo);
            if (registro[0] is '1' or '2' or 'u' && (conferir is null || conferir(nome)))
            {
                var hash = await HashLocalAsync(repo, nome, cancelar);
                if (hash is not null) arquivo = arquivo with { Assinatura = referencia + registro[..(registro.Length - nome.Length)] + hash };
            }
            arquivos.Add(arquivo);
        }
        return Resultado.Ok<IReadOnlyList<ArquivoAlterado>>(OrdenarPorPasta(arquivos));
    }

    static async Task<string?> HashLocalAsync(string repo, string nome, CancellationToken cancelar)
    {
        var caminho = Path.Combine(repo, nome);
        try
        {
            for (var p = caminho; p != repo && p is not null; p = Path.GetDirectoryName(p))
                if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) return null;
            using var leitura = File.OpenRead(caminho);
            return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(leitura, cancelar));
        }
        catch (FileNotFoundException) { return "ausente"; }
        catch (DirectoryNotFoundException) { return "ausente"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarLocaisAsync(
        string repo, EscopoDoDiff escopo, CancellationToken cancelar = default) =>
        ListarLocaisAsync(repo, escopo, incluirAssinaturas: true, cancelar);

    public async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarLocaisAsync(
        string repo, EscopoDoDiff escopo, bool incluirAssinaturas, CancellationToken cancelar = default)
    {
        var resultado = await ListarEstadoAsync(repo, incluirAssinaturas ? null : static _ => false, cancelar);
        if (!resultado.EhOk) return resultado;
        IReadOnlyList<ArquivoAlterado> arquivos = escopo switch
        {
            EscopoDoDiff.Staging => [.. resultado.Valor.Where(a => a.EstaEmStaging)],
            EscopoDoDiff.AreaDeTrabalho => [.. resultado.Valor.Where(a => a.CodigoStatus[1] != ' ')],
            _ => resultado.Valor,
        };
        return Resultado.Ok(await IncluirContagensAsync(repo, arquivos, escopo, cancelar));
    }

    /// <summary>Diff do arquivo inteiro. Novo ou excluído: um dos lados vazio. Renomeado: o lado esquerdo é o caminho antigo no HEAD.</summary>
    public async Task<Resultado<ModeloDiff>> MontarAsync(string repo, ArquivoAlterado arquivo, CancellationToken cancelar = default) =>
        await MontarLocalAsync(repo, arquivo, EscopoDoDiff.Todas, cancelar);

    public Task<Resultado<ModeloDiff>> MontarLocalAsync(string repo, ArquivoAlterado arquivo, EscopoDoDiff escopo, CancellationToken cancelar = default) =>
        MontarLocalAsync(repo, arquivo, escopo, comparar: true, cancelar);

    /// <summary>
    /// Os mesmos lados da prévia local, sem compará-los: aplicar trecho e copiar patch só conferem se a prévia ainda vale.
    /// Texto igual tem a comparação da prévia; texto diferente recusa a ação.
    /// </summary>
    internal Task<Resultado<ModeloDiff>> LerLocalAsync(string repo, ArquivoAlterado arquivo, EscopoDoDiff escopo, CancellationToken cancelar = default) =>
        MontarLocalAsync(repo, arquivo, escopo, comparar: false, cancelar);

    async Task<Resultado<ModeloDiff>> MontarLocalAsync(string repo, ArquivoAlterado arquivo, EscopoDoDiff escopo, bool comparar, CancellationToken cancelar)
    {
        string? referencia = null;
        if (escopo != EscopoDoDiff.Todas && arquivo.Tipo == TipoAlteracao.Modificado)
        {
            var estado = await git.ExecutarAsync(Git.Em(repo).Opcao("--literal-pathspecs").Comando("status")
                .Opcao("--porcelain=v2").Opcao("--branch").Opcao("--no-ahead-behind").Opcao("-uno").Caminhos([arquivo.Caminho]), cancelar);
            if (!estado.EhOk) return Resultado.Falha<ModeloDiff>(estado.Erro);
            referencia = string.Join('\n', estado.Valor.Linhas().Where(l =>
                l.StartsWith("# branch.oid ", StringComparison.Ordinal) || l.StartsWith("# branch.head ", StringComparison.Ordinal)));
        }
        var nomeNoHead = arquivo.Antigo ?? arquivo.Caminho;
        var nomeNoIndice = arquivo.CodigoStatus.EndsWith('R') ? nomeNoHead : arquivo.Caminho;
        var temBaseCommitada = escopo != EscopoDoDiff.AreaDeTrabalho && arquivo.Tipo != TipoAlteracao.Novo;
        var revisao = temBaseCommitada ? await FixarHeadLocalAsync(repo, referencia, cancelar) : null;
        var antes = escopo == EscopoDoDiff.AreaDeTrabalho
            ? await LerVersaoFiltradaAsync(repo, ":" + nomeNoIndice, cancelar)
            : revisao is null ? null : await LerVersaoFiltradaAsync(repo, $"{revisao}:{nomeNoHead}", cancelar);
        cancelar.ThrowIfCancellationRequested();
        if (escopo == EscopoDoDiff.Staging)
        {
            var indice = await LerVersaoFiltradaAsync(repo, ":" + nomeNoIndice, cancelar);
            return (await MontarConteudoAsync(antes, indice, comparar, cancelar)).Mapear(m => ComOrigemLocal(m, referencia, revisao));
        }
        var caminho = Path.Combine(repo, arquivo.Caminho.Replace('/', Path.DirectorySeparatorChar));
        if (TamanhoDe(caminho) > LimiteDeBytes || antes?.LongLength > LimiteDeBytes)
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.MuitoGrande));

        var (atual, erro) = await LerSeExistirAsync(caminho, cancelar);
        if (erro is not null) return Resultado.Falha<ModeloDiff>(Mensagens.Formatar("DiffNaoLeu", arquivo.Nome), erro);
        return (await MontarConteudoAsync(antes, atual, comparar, cancelar)).Mapear(m => ComOrigemLocal(m, referencia, revisao));
    }

    static ModeloDiff ComOrigemLocal(ModeloDiff modelo, string? referencia, string? revisao) =>
        modelo with { ReferenciaLocal = referencia, RevisaoEsquerda = modelo.Esquerda is null ? null : revisao };

    async Task<string?> FixarHeadLocalAsync(string repo, string? referencia, CancellationToken cancelar)
    {
        const string chave = "# branch.oid ";
        var status = referencia?.Split('\n').FirstOrDefault(l => l.StartsWith(chave, StringComparison.Ordinal));
        if (status?[chave.Length..] is { } hash) return hash is "(initial)" ? null : hash;
        var head = await new ExploradorGit(git).ResolverComCancelamentoAsync(repo, "HEAD", cancelar);
        return head.EhOk ? head.Valor : null;
    }

    Task<Resultado<ModeloDiff>> MontarConteudoAsync(byte[]? antes, byte[]? atual, CancellationToken cancelar) =>
        MontarConteudoAsync(antes, atual, comparar: true, cancelar);

    async Task<Resultado<ModeloDiff>> MontarConteudoAsync(byte[]? antes, byte[]? atual, bool comparar, CancellationToken cancelar)
    {
        cancelar.ThrowIfCancellationRequested();
        if (antes?.LongLength > LimiteDeBytes || atual?.LongLength > LimiteDeBytes)
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.MuitoGrande));
        var (novo, excluido) = (antes is null && atual is not null, atual is null && antes is not null);
        if (ImagemRaster(antes) || ImagemRaster(atual))
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.Imagem, novo, excluido) with
            {
                ImagemEsquerda = antes,
                ImagemDireita = atual,
            });

        if ((atual is not null && Codificacoes.Binario(atual)) || (antes is not null && Codificacoes.Binario(antes)))
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.Binario, novo, excluido));

        return Resultado.Ok(await Task.Run(() =>
        {
            var (esquerda, direita) = (antes is null ? null : ArquivoTexto.De(antes), atual is null ? null : ArquivoTexto.De(atual));
            if (!comparar) return new ModeloDiff(esquerda, direita, []);
            Interlocked.Increment(ref _comparacoes);
            return _construtor.Construir(esquerda, direita, cancelar);
        }, cancelar));
    }

    static bool ImagemRaster(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
        || bytes.StartsWith(new byte[] { 255, 216, 255 })
        || (bytes.Length >= 26 && bytes.StartsWith("BM"u8)
            && bytes[6..10].SequenceEqual(stackalloc byte[4]));

    static List<ArquivoAlterado> OrdenarPorPasta(IEnumerable<ArquivoAlterado> arquivos) =>
        arquivos.OrderBy(a => a.Pasta, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Nome, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Conteúdo como um checkout gravaria (aplica core.autocrlf e .gitattributes). Com o conteúdo cru do HEAD,
    /// todo arquivo de um repositório com autocrlf apareceria com todas as linhas mudando o fim de linha.
    /// </summary>
    async Task<byte[]?> LerVersaoFiltradaAsync(string repo, string objeto, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cat-file").Opcao("--filters").Argumento(objeto), cancelar);
        return saida.Sucesso ? saida.Saida : null;
    }

    static long TamanhoDe(string caminho) => File.Exists(caminho) ? new FileInfo(caminho).Length : 0;

    static async Task<(byte[]? Bytes, string? Erro)> LerSeExistirAsync(string caminho, CancellationToken cancelar)
    {
        if (!File.Exists(caminho)) return (null, null);
        try
        {
            using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096, useAsync: true);
            var bytes = new byte[arquivo.Length];
            await arquivo.ReadExactlyAsync(bytes, cancelar);
            return (bytes, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, e.Message);
        }
    }
}
