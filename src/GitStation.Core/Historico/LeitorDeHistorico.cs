namespace GitStation.Core.Historico;

/// <summary>Lê commits na ordem do Git. A busca local usa <see cref="IndiceCommits"/>.</summary>
public sealed partial class LeitorDeHistorico(IGit git)
{
    const char Separador = '\x1f';
    const string FormatoDaLinha = "--format=%H%x1f%an%x1f%ae%x1f%at%x1f%D%x1f%P%x1f%s";

    /// <param name="escopo">Vazio é todas as branches; senão, um ref (branch, origin/branch ou tag).</param>
    public Task<Resultado<IReadOnlyList<CommitLinha>>> LerAsync(string repo, string escopo = "", bool merges = true, CancellationToken cancelar = default) =>
        LerAsync(repo, escopo, merges, null, cancelar);

    public Task<Resultado<IReadOnlyList<CommitLinha>>> LerPrimeirosAsync(string repo, string escopo, bool merges, int limite, CancellationToken cancelar = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limite);
        return LerAsync(repo, escopo, merges, limite, cancelar);
    }

    async Task<Resultado<IReadOnlyList<CommitLinha>>> LerAsync(string repo, string escopo, bool merges, int? limite, CancellationToken cancelar)
    {
        var todas = string.IsNullOrWhiteSpace(escopo);
        var args = Ordenar(Git.Em(repo).Comando("log"), todas, merges);
        if (limite is int maximo) args = args.Opcao("--max-count", maximo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return await LerLinhasAsync(SelecionarEscopo(args.Opcao(FormatoDaLinha), escopo, todas), cancelar);
    }

    static GitArgs Ordenar(GitArgs args, bool todas, bool merges)
    {
        args = args.Opcao(todas ? "--date-order" : "--topo-order");
        return merges ? args : args.Opcao("--no-merges");
    }

    static GitArgs SelecionarEscopo(GitArgs args, string escopo, bool todas) =>
        todas ? args.Opcao("--all") : args.Opcao("--end-of-options").Argumento(escopo.Trim()).Opcao("--");

    async Task<Resultado<IReadOnlyList<CommitLinha>>> LerLinhasAsync(GitArgs args, CancellationToken cancelar)
    {
        var saida = await git.ExecutarAsync(args.ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return saida.Mapear<IReadOnlyList<CommitLinha>>(s =>
        {
            var textos = new Dictionary<string, string>(StringComparer.Ordinal);
            return [.. s.Linhas().Select(l => Interpretar(l, textos)).OfType<CommitLinha>()];
        });
    }

    /// <summary>Se o ref aponta para um commit neste repositório: separa "projeto sem esta branch" de outra falha do log.</summary>
    public async Task<bool> ReferenciaExisteAsync(string repo, string referencia, CancellationToken cancelar = default)
    {
        var args = Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options").Argumento(referencia.Trim() + "^{commit}");
        return (await git.ExecutarBrutoAsync(args, cancelar)).Sucesso;
    }

    /// <param name="formatoDeData">Valor de <c>--date</c> do git.</param>
    public async Task<CommitResumido> LerCommitAsync(string repo, string hash, string formatoDeData = "short", CancellationToken cancelar = default)
    {
        var args = Git.Em(repo).Comando("log").Opcao("-1").Opcao("--date=" + formatoDeData).Opcao("--format=%H%x1f%h%x1f%ad%x1f%an%x1f%s").Argumento(hash);
        var partes = (await git.ExecutarBrutoAsync(args, cancelar)).PrimeiraLinha().Split(Separador);
        return partes.Length < 5
            ? new(hash, hash[..Math.Min(9, hash.Length)], "", "", "")
            : new(partes[0], partes[1], partes[2], partes[3], partes[4]);
    }

    /// <summary>Vários commits num processo só, na ordem pedida. Hash que não se lê volta só com o hash, como em <see cref="LerCommitAsync"/>.</summary>
    /// <param name="formatoDeData">Valor de <c>--date</c> do git.</param>
    public async Task<IReadOnlyList<CommitResumido>> LerCommitsAsync(
        string repo, IReadOnlyList<string> hashes, string formatoDeData = "short", CancellationToken cancelar = default)
    {
        var lidos = await new ConsultasGit(git).CommitsAsync(repo, hashes, "%h%x1f%ad%x1f%an%x1f%s", ["--date=" + formatoDeData], cancelar);
        return [.. hashes.Select(hash => lidos.TryGetValue(hash, out var texto) && texto.Split(Separador) is { Length: 4 } p
            ? new CommitResumido(hash, p[0], p[1], p[2], p[3])
            : new CommitResumido(hash, hash[..Math.Min(9, hash.Length)], "", "", ""))];
    }

    /// <summary>
    /// Branches de cada commit. Com até <see cref="CommitsSemMapa"/> commits, um <c>branch --contains</c> por commit; acima disso,
    /// o <see cref="MapaBranches"/> responde todos com dois processos. Quem já tem o mapa (a grade do histórico) o passa e não roda nenhum.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BranchesDosCommitsAsync(
        string repo, IEnumerable<string> hashes, MapaBranches? mapa = null, CancellationToken cancelar = default)
    {
        var lista = hashes.Distinct(StringComparer.Ordinal).ToArray();
        if (mapa is null && lista.Length > CommitsSemMapa && await MontarMapaAsync(repo, cancelar) is { EhOk: true } montado)
            mapa = montado.Valor;
        var branches = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var hash in lista)
            branches[hash] = mapa?.De(hash) ?? await BranchesDoCommitAsync(repo, hash, cancelar);
        return branches;
    }

    /// <summary>O texto de <see cref="OndeEstaAsync"/> para vários commits, com o custo de <see cref="BranchesDosCommitsAsync"/>.</summary>
    public async Task<IReadOnlyDictionary<string, string>> OndeEstaoAsync(
        string repo, IEnumerable<string> hashes, MapaBranches? mapa = null, CancellationToken cancelar = default) =>
        (await BranchesDosCommitsAsync(repo, hashes, mapa, cancelar)).ToDictionary(p => p.Key, p => ResumoBranches(BranchesLimpas(p.Value)), StringComparer.Ordinal);

    /// <summary>Até aqui, um processo por commit sai mais barato que montar o mapa (que percorre o histórico das branches).</summary>
    internal const int CommitsSemMapa = 2;

    public async Task<IReadOnlyList<string>> BranchesDoCommitAsync(string repo, string hash, CancellationToken cancelar = default) =>
        (await ConsultarBranchesDoCommitAsync(repo, hash, cancelar)).ValorOu([]);

    public async Task<Resultado<IReadOnlyList<string>>> ConsultarBranchesDoCommitAsync(string repo, string hash, CancellationToken cancelar = default)
    {
        var args = Git.Em(repo).Comando("branch").Opcao("-a").Opcao("--contains").Argumento(hash).Opcao("--format=%(refname:short)");
        return (await git.ExecutarAsync(args, cancelar)).Mapear<IReadOnlyList<string>>(s => s.Linhas()
            .Where(n => n.Length > 0 && n is not "HEAD" and not "origin"
                && !n.EndsWith("/HEAD", StringComparison.Ordinal) && !n.StartsWith('(')).ToArray());
    }

    /// <summary>Texto curto das branches que contêm o commit, para uma célula ou rótulo.</summary>
    public async Task<string> OndeEstaAsync(string repo, string hash, CancellationToken cancelar = default) =>
        ResumoBranches(BranchesLimpas(await BranchesDoCommitAsync(repo, hash, cancelar)));

    /// <summary>Sem o HEAD e sem repetir "x" quando existe "origin/x".</summary>
    public static IReadOnlyList<string> BranchesLimpas(IEnumerable<string> brutas)
    {
        // "origin" sozinho é o origin/HEAD abreviado pelo git
        var nomes = brutas.Select(b => b.Trim())
            .Where(n => n.Length > 0 && n is not "HEAD" and not "origin" && !n.EndsWith("/HEAD", StringComparison.Ordinal) && !n.StartsWith('('))
            .ToList();
        var todos = new HashSet<string>(nomes);
        return nomes.FindAll(n => n.IndexOf('/') is var i && (i < 0 || !todos.Contains(n[(i + 1)..])));
    }

    /// <summary>No máximo 3 nomes e "+N" para o resto.</summary>
    public static string ResumoBranches(IReadOnlyList<string> limpas) =>
        limpas.Count == 0 ? Mensagens.Ler("HistoricoNenhumaBranch") : string.Join(", ", limpas.Take(3)) + (limpas.Count > 3 ? $" +{limpas.Count - 3}" : "");

    public async Task<Resultado<MapaBranches>> MontarMapaAsync(string repo, CancellationToken cancelar = default)
    {
        try
        {
            cancelar.ThrowIfCancellationRequested();
            var refs = await git.ExecutarAsync(Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(objectname) %(refname)").Argumento("refs/heads").Argumento("refs/remotes"), cancelar);
            cancelar.ThrowIfCancellationRequested();
            if (!refs.EhOk) return Resultado.Falha<MapaBranches>(refs.Erro);

            var args = Git.Em(repo).Comando("rev-list").Opcao("--topo-order").Opcao("--parents").Opcao("--branches").Opcao("--remotes").ComTimeout(ConsultasGit.TempoLongo);
            var grafo = await git.ExecutarAsync(args, cancelar);
            cancelar.ThrowIfCancellationRequested();
            return grafo.Mapear(g => MapaBranches.Montar(Pontas(refs.Valor), g.Linhas(), cancelar));
        }
        catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
        {
            return Resultado.Falha<MapaBranches>(Erro.Cancelado);
        }
    }

    static List<(string Nome, string Hash)> Pontas(SaidaProcesso refs)
    {
        var pontas = new List<(string, string)>();
        foreach (var linha in refs.Linhas())
        {
            var espaco = linha.IndexOf(' ');
            if (espaco <= 0) continue;
            var referencia = linha[(espaco + 1)..].Trim();
            var nome = referencia.StartsWith("refs/heads/", StringComparison.Ordinal) ? referencia[11..]
                : referencia.StartsWith("refs/remotes/", StringComparison.Ordinal) ? referencia[13..] : referencia;
            if (nome != "HEAD" && !nome.EndsWith("/HEAD", StringComparison.Ordinal)) pontas.Add((nome, linha[..espaco]));
        }

        return pontas;
    }

    static CommitLinha? Interpretar(string linha, Dictionary<string, string> textos)
    {
        var p = linha.Split(Separador);
        if (p.Length < 7 || p[0].Length < 7) return null;
        _ = long.TryParse(p[3], out var segundos);
        var data = DateTimeOffset.FromUnixTimeSeconds(segundos).LocalDateTime;
        var pais = p[5].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < pais.Length; i++) pais[i] = Unico(textos, pais[i]);
        var autor = Unico(textos, p[1]);
        var email = Unico(textos, p[2]);
        return new CommitLinha(Unico(textos, p[0]), autor, email, p[6], Unico(textos, p[4]), data, merge: pais.Length > 1,
            pais: pais, autorTexto: Unico(textos, CommitLinha.TextoDoAutor(autor, email)));
    }

    /// <summary>
    /// Uma instância por texto igual dentro da leitura: autor, e-mail e refs se repetem em milhares de commits, e o hash de cada
    /// commit volta como pai do seguinte. Num histórico de 27 mil commits isso tira ~7 MB de strings repetidas.
    /// </summary>
    static string Unico(Dictionary<string, string> textos, string texto)
    {
        if (texto.Length == 0) return "";
        if (textos.TryGetValue(texto, out var existente)) return existente;
        textos.Add(texto, texto);
        return texto;
    }
}
