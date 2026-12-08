using System.Globalization;

namespace GitStation.Core.Operacoes.Tags;

/// <param name="Hash">Commit completo.</param>
/// <param name="Data">Vazia quando o commit ainda não está neste computador (veio só pelo ls-remote).</param>
public sealed record CommitDaTag(string Hash, string Data = "", string Assunto = "")
{
    public string Curto => Hash.Length > 9 ? Hash[..9] : Hash;

    public override string ToString() =>
        Data.Length > 0 ? $"{Curto} {Data} \"{Assunto}\"" : Mensagens.Formatar("TagCommitNaoBaixado", Curto);
}

/// <summary>Tag que existe aqui e no origin, apontando para commits diferentes.</summary>
public sealed record TagDivergente(string Nome, CommitDaTag Local, CommitDaTag Origin)
{
    public string Descrever() => Mensagens.Formatar("TagDivergenteLinha", Nome, Local, Origin);

    /// <summary>"Local: …" e "Origin: …", uma linha cada (listas e perguntas, onde a linha única não cabe).</summary>
    public IReadOnlyList<string> Lados => [Mensagens.Formatar("TagLadoLocal", Local), Mensagens.Formatar("TagLadoOrigin", Origin)];
}

/// <param name="Aviso">O backup não foi para o origin.</param>
public sealed record TagAtualizada(string Backup, string? Aviso = null);

/// <param name="Atualizou">A tag local foi para o commit do origin.</param>
/// <param name="Nota">O que aconteceu com a tag, para o resumo; nulo se ela não divergia.</param>
public sealed record DecisaoDeTag(bool Atualizou, string? Nota, Erro? Erro = null);

/// <summary>
/// Tags que divergem do origin. O git nunca move uma tag local que já existe ("would clobber existing tag"): o fetch falha
/// ou, sem <c>--tags</c>, segue em silêncio com a tag antiga. Aqui se compara o commit real (o <c>^{}</c> das anotadas) e só se
/// atualiza uma tag por vez, com backup local, depois de conferir que nada mudou desde a prévia.
/// </summary>
public sealed class TagsDoOrigin(IGit git)
{
    readonly ConsultasGit _consultas = new(git);

    /// <summary>Nomes das tags que o fetch recusou por já existirem aqui em outro commit.</summary>
    public static IReadOnlyList<string> Recusadas(string saidaDoFetch) => FalhasDoGit.TagsRecusadas(saidaDoFetch);

    /// <param name="recusadas">Do fetch: entram mesmo com o mesmo commit (só o objeto da tag anotada mudou).</param>
    public async Task<Resultado<IReadOnlyList<TagDivergente>>> ListarAsync(
        string repo, IReadOnlyCollection<string>? recusadas = null, CancellationToken cancelar = default)
    {
        var origin = await LerOriginAsync(repo, cancelar);
        if (!origin.EhOk) return Resultado.Falha<IReadOnlyList<TagDivergente>>(origin.Erro);
        var locais = await LerLocaisAsync(repo, cancelar);
        var pares = new List<(string Nome, string Local, string Origin)>();
        foreach (var (nome, commitDoOrigin) in origin.Valor.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            if (!locais.TryGetValue(nome, out var commitLocal)) continue;
            if (commitLocal == commitDoOrigin && recusadas?.Contains(nome) != true) continue;
            pares.Add((nome, commitLocal, commitDoOrigin));
        }

        var descritos = await _consultas.CommitsAsync(repo, pares.SelectMany(p => new[] { p.Local, p.Origin }), "%cs%x00%s", cancelar: cancelar);
        return Resultado.Ok<IReadOnlyList<TagDivergente>>([.. pares.Select(p => new TagDivergente(p.Nome, Descrever(descritos, p.Local), Descrever(descritos, p.Origin)))]);
    }

    /// <summary>A tag diverge do origin? Nulo se não, se o origin não tem a tag ou se não deu para consultar (sem rede).</summary>
    public async Task<TagDivergente?> CompararAsync(string repo, string nome, CancellationToken cancelar = default)
    {
        var lista = await ListarAsync(repo, null, cancelar);
        return lista.EhOk ? lista.Valor.FirstOrDefault(t => t.Nome == nome) : null;
    }

    /// <summary>
    /// Leva a tag local para o commit do origin: confere que as duas pontas ainda são as de <paramref name="esperada"/>, guarda a
    /// local em <c>backup/tag-*</c> (só aqui, salvo <paramref name="enviarBackup"/>) e busca só esta tag com <c>--force</c>.
    /// </summary>
    public async Task<Resultado<TagAtualizada>> AtualizarAsync(string repo, TagDivergente esperada, bool enviarBackup, DateTime data, CancellationToken cancelar = default)
    {
        var nome = esperada.Nome;
        var atual = await CompararAsync(repo, nome, cancelar);
        if (atual is null || atual.Local.Hash != esperada.Local.Hash || atual.Origin.Hash != esperada.Origin.Hash)
            return Resultado.Falha<TagAtualizada>(Mensagens.Formatar("TagMudouDesdeAPrevia", nome), null, Mensagens.Ler("TagVejaDeNovo"));

        var backup = $"backup/tag-{nome.Replace('/', '-')}-{data.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        if (!await _consultas.NomeDeBranchValidoAsync(backup, cancelar) || await _consultas.RefExisteAsync(repo, "refs/heads/" + backup, cancelar))
            return Resultado.Falha<TagAtualizada>(Mensagens.Formatar("TagBackupInvalido", backup));
        var criar = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Opcao("--end-of-options").Argumento(backup).Argumento(esperada.Local.Hash), cancelar);
        if (!criar.EhOk) return Resultado.Falha<TagAtualizada>(new Erro(Mensagens.Ler("TagBackupNaoCriado"), criar.Erro.ToString()));

        var buscar = await git.ExecutarAsync(Git.Em(repo).Comando("fetch").Opcao("--no-tags").Opcao("--force").Opcao("--end-of-options")
            .Argumento("origin").Argumento("tag").Argumento(nome).ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (!buscar.EhOk) return Resultado.Falha<TagAtualizada>(new Erro(Mensagens.Formatar("TagNaoAtualizou", nome), buscar.Erro.ToString(), Mensagens.Formatar("TagBackupEm", backup)));

        // O origin pode ter mudado entre a conferência e o fetch: a tag fica onde o origin está, e o resumo diz.
        var agora = await CommitLocalAsync(repo, nome, cancelar);
        if (agora != esperada.Origin.Hash)
            return Resultado.Falha<TagAtualizada>(Mensagens.Formatar("TagMudouDuranteAtualizacao", nome, agora.Length > 9 ? agora[..9] : agora), null, Mensagens.Formatar("TagBackupEm", backup));

        if (enviarBackup)
        {
            var push = await git.ExecutarAsync(Git.Em(repo).Comando("push").Opcao("--end-of-options").Argumento("origin")
                .Argumento($"refs/heads/{backup}:refs/heads/{backup}").ComTimeout(ConsultasGit.TempoLongo), cancelar);
            if (!push.EhOk) return Resultado.Ok(new TagAtualizada(backup, Mensagens.Formatar("TagBackupNaoEnviado", backup, push.Erro.Causa)));
        }

        return Resultado.Ok(new TagAtualizada(backup));
    }

    /// <summary>
    /// Antes de usar a tag (checkout, alinhamento): se ela diverge do origin, pergunta qual usar. Nunca vai para o commit
    /// antigo em silêncio; sem rede ou sem a tag no origin, segue com a local.
    /// </summary>
    public async Task<DecisaoDeTag> DecidirAsync(string repo, string projeto, string nome, IServicoDeDialogos dialogos, CancellationToken cancelar = default)
    {
        if (await CompararAsync(repo, nome, cancelar) is not { } divergente) return new(false, null);
        var previa = new Previa(Mensagens.Formatar("TagDivergeTitulo", nome), Mensagens.Formatar("TagDivergePergunta", projeto, nome),
            divergente.Lados)
        {
            Confirmar = Mensagens.Ler("TagUsarDoOrigin"),
            Recusar = Mensagens.Ler("TagManterLocal"),
        };
        if (!await dialogos.ConfirmarAsync(previa)) return new(false, Mensagens.Formatar("TagMantidaLocal", nome, divergente.Local.Curto));

        var atualizou = await AtualizarAsync(repo, divergente, enviarBackup: false, DateTime.Now, cancelar);
        return atualizou.EhOk
            ? new(true, Mensagens.Formatar("TagAtualizadaComBackup", nome, divergente.Origin.Curto, atualizou.Valor.Backup))
            : new(false, null, atualizou.Erro);
    }

    async Task<Resultado<Dictionary<string, string>>> LerOriginAsync(string repo, CancellationToken cancelar)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("ls-remote").Opcao("--tags").Opcao("--end-of-options").Argumento("origin")
            .ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (!saida.EhOk) return Resultado.Falha<Dictionary<string, string>>(saida.Erro);

        // Anotada: a linha "^{}" traz o commit e vale mais que a do objeto da tag.
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var linha in saida.Valor.Linhas())
        {
            var partes = linha.Split('\t');
            if (partes.Length != 2 || !partes[1].StartsWith("refs/tags/", StringComparison.Ordinal)) continue;
            var nome = partes[1]["refs/tags/".Length..];
            if (nome.EndsWith("^{}", StringComparison.Ordinal)) tags[nome[..^3]] = partes[0];
            else tags.TryAdd(nome, partes[0]);
        }

        return Resultado.Ok(tags);
    }

    async Task<Dictionary<string, string>> LerLocaisAsync(string repo, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("for-each-ref")
            .Opcao("--format=%(refname:strip=2)%00%(objecttype)%00%(objectname)%00%(*objecttype)%00%(*objectname)").Argumento("refs/tags"), cancelar);
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var linha in saida.Linhas())
        {
            var p = linha.Split('\0');
            if (p.Length != 5) continue;
            if (p[1] == "commit") tags[p[0]] = p[2];
            else if (p[1] == "tag" && p[3] == "commit") tags[p[0]] = p[4];
        }

        return tags;
    }

    async Task<string> CommitLocalAsync(string repo, string nome, CancellationToken cancelar) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options")
            .Argumento($"refs/tags/{nome}^{{commit}}"), cancelar)).PrimeiraLinha().Trim();

    /// <summary>Data e assunto lidos de uma vez para todas as tags; o commit do origin pode ainda não ter vindo no fetch.</summary>
    static CommitDaTag Descrever(IReadOnlyDictionary<string, string> descritos, string hash) =>
        descritos.TryGetValue(hash, out var texto) && texto.Split('\0') is { Length: 2 } partes ? new(hash, partes[0], partes[1]) : new(hash);
}
