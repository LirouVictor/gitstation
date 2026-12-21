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

    /// <summary>Confere vários arquivos novos com um único status; devolve o caminho de cada um, na mesma ordem.</summary>
    public async Task<IReadOnlyList<Resultado<string>>> LocalizarArquivosNovosAsync(
        string repo, IReadOnlyList<ArquivoAlterado> arquivos, CancellationToken cancelar = default)
    {
        var lista = await ListarEstadoAsync(repo, _ => false, cancelar);
        if (!lista.EhOk) return [.. arquivos.Select(_ => Resultado.Falha<string>(lista.Erro))];
        var atuais = lista.Valor.ToHashSet();
        return [.. arquivos.Select(a => ValidarArquivoNovo(repo, a, atuais))];
    }

    static Resultado<string> ValidarArquivoNovo(string repo, ArquivoAlterado arquivo, HashSet<ArquivoAlterado> atuais)
    {
        if (arquivo.Tipo != TipoAlteracao.Novo || !atuais.Contains(arquivo))
            return Resultado.Falha<string>(Mensagens.Ler("DiffNaoEhMaisNovo"));

        return ValidarCaminhoNovo(repo, arquivo.Caminho);
    }

    static Resultado<string> ValidarCaminhoNovo(string repo, string nome)
    {
        try
        {
            var raiz = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));
            var caminho = Path.GetFullPath(nome, raiz);
            var relativo = Path.GetRelativePath(raiz, caminho);
            if (Path.IsPathRooted(relativo) || relativo == ".." || relativo.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                return Resultado.Falha<string>(Mensagens.Ler("DiffForaDoRepositorio"));

            var atributos = File.GetAttributes(caminho);
            if ((atributos & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return Resultado.Falha<string>(Mensagens.Ler("DiffArquivoComum"));
            for (var pasta = Path.GetDirectoryName(caminho); pasta is not null && !pasta.Equals(raiz, StringComparison.OrdinalIgnoreCase); pasta = Path.GetDirectoryName(pasta))
                if (File.GetAttributes(pasta).HasFlag(FileAttributes.ReparsePoint))
                    return Resultado.Falha<string>(Mensagens.Ler("DiffAtravessaJuncao"));

            return Resultado.Ok(caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Resultado.Falha<string>(Mensagens.Ler("DiffNaoLocalizouNovo"), ex.Message);
        }
    }

    public async Task<Resultado<Nada>> DescartarAsync(string repo, ArquivoAlterado arquivo, CancellationToken cancelar = default) =>
        (await DescartarAsync(repo, [arquivo], cancelar))[0];

    /// <summary>
    /// Descarta vários arquivos com um único status e poucos <c>git restore</c> (agrupados pelo tamanho da linha de comando).
    /// Se um grupo falhar, os arquivos dele são restaurados um a um, para dizer qual falhou. Resultados na mesma ordem.
    /// </summary>
    public async Task<IReadOnlyList<Resultado<Nada>>> DescartarAsync(string repo, IReadOnlyList<ArquivoAlterado> arquivos, CancellationToken cancelar = default)
    {
        var andamento = await new ConsultasGit(git).OperacaoEmAndamentoAsync(repo, cancelar);
        if (andamento.Length > 0 && arquivos.All(a => a.Tipo != TipoAlteracao.EmConflito))
            return [.. arquivos.Select(_ => Resultado.Falha<Nada>(andamento, Mensagens.Ler("DiffConcluaOuAborte")))];

        var nomes = arquivos.Select(a => a.Caminho).ToHashSet(StringComparer.Ordinal);
        var lista = await ListarEstadoAsync(repo, nomes.Contains, cancelar);
        if (!lista.EhOk) return [.. arquivos.Select(_ => Resultado.Falha<Nada>(lista.Erro))];
        var atuais = lista.Valor.ToHashSet();

        var resultados = new Resultado<Nada>[arquivos.Count];
        var grupos = new List<List<(int Indice, IReadOnlyList<string> Caminhos)>> { new() };
        var tamanho = 0;
        for (var i = 0; i < arquivos.Count; i++)
        {
            if (andamento.Length > 0 && arquivos[i].Tipo != TipoAlteracao.EmConflito)
            {
                resultados[i] = Resultado.Falha<Nada>(andamento, Mensagens.Ler("DiffConcluaOuAborte"));
                continue;
            }
            var caminhos = ValidarDescarte(repo, arquivos[i], atuais);
            if (!caminhos.EhOk)
            {
                resultados[i] = Resultado.Falha<Nada>(caminhos.Erro);
                continue;
            }
            var custo = caminhos.Valor.Sum(c => c.Length + 3);
            if (tamanho + custo > LimiteDaLinhaDeComando && grupos[^1].Count > 0)
            {
                grupos.Add([]);
                tamanho = 0;
            }
            grupos[^1].Add((i, caminhos.Valor));
            tamanho += custo;
        }

        foreach (var grupo in grupos.Where(g => g.Count > 0))
        {
            var todos = await RestaurarAsync(repo, grupo.SelectMany(g => g.Caminhos), cancelar);
            if (todos.EhOk || grupo.Count == 1)
            {
                foreach (var (indice, _) in grupo) resultados[indice] = todos;
                continue;
            }
            foreach (var (indice, caminhos) in grupo) resultados[indice] = await RestaurarAsync(repo, caminhos, cancelar);
        }
        return resultados;
    }

    // Folga para o limite de 32 mil caracteres do Windows, já contando o executável e as opções.
    const int LimiteDaLinhaDeComando = 24_000;

    async Task<Resultado<Nada>> RestaurarAsync(string repo, IEnumerable<string> caminhos, CancellationToken cancelar)
    {
        var comando = Git.Em(repo).Opcao("--literal-pathspecs").Comando("restore")
            .Opcao("--source=HEAD").Opcao("--staged").Opcao("--worktree").Caminhos(caminhos);
        var resultado = await git.ExecutarAsync(comando, cancelar);
        return resultado.EhOk ? Resultado.Ok() : Resultado.Falha<Nada>(resultado.Erro);
    }

    static Resultado<IReadOnlyList<string>> ValidarDescarte(string repo, ArquivoAlterado arquivo, HashSet<ArquivoAlterado> atuais)
    {
        if (arquivo.Assinatura is null || !atuais.Contains(arquivo))
            return Resultado.Falha<IReadOnlyList<string>>(Mensagens.Ler("DiffStatusMudou"));
        if (arquivo.Tipo == TipoAlteracao.Novo)
            return Resultado.Falha<IReadOnlyList<string>>(Mensagens.Ler("DiffArquivoRastreado"));
        if (Directory.Exists(Path.Combine(repo, arquivo.Caminho)))
            return Resultado.Falha<IReadOnlyList<string>>(Mensagens.Ler("DiffSoArquivos"));

        if (arquivo.Antigo is not { } antigo) return Resultado.Ok<IReadOnlyList<string>>([arquivo.Caminho]);
        var caminhoAntigo = Path.Combine(repo, antigo);
        if (!antigo.Equals(arquivo.Caminho, StringComparison.OrdinalIgnoreCase)
            && (File.Exists(caminhoAntigo) || Directory.Exists(caminhoAntigo)))
            return Resultado.Falha<IReadOnlyList<string>>(Mensagens.Ler("DiffRenameOcupado"));
        return Resultado.Ok<IReadOnlyList<string>>([arquivo.Caminho, antigo]);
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
            return _construtor.Construir(esquerda, direita);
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
