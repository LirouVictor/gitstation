namespace GitStation.Core.Diff;

internal sealed record EstadoDoConflito(string Caminho, string Repositorio, string Indice, byte[]? Conteudo)
{
    public bool MesmoIndice(EstadoDoConflito outro) =>
        Caminho == outro.Caminho && Repositorio == outro.Repositorio && Indice == outro.Indice;

    public bool MesmoDisco(EstadoDoConflito outro) => ConteudosIguais(Conteudo, outro.Conteudo);

    static bool ConteudosIguais(byte[]? primeiro, byte[]? segundo) =>
        primeiro is null ? segundo is null : segundo is not null && primeiro.AsSpan().SequenceEqual(segundo);
}

internal sealed class LeitorDoEstadoDoConflito(IGit git)
{
    static readonly string[] _referenciasDaOperacao =
    [
        "HEAD", "MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "REBASE_HEAD",
        "rebase-merge/head-name", "rebase-merge/onto", "rebase-apply/head-name", "rebase-apply/onto",
    ];

    public static Erro Mudou => new(Mensagens.Ler("ConflitoMudou"), null, Mensagens.Ler("ConflitoAtualizeLista"));

    public async Task<Resultado<EstadoDoConflito>> LerAsync(string repo, string arquivo, CancellationToken cancelar)
    {
        // Os dois só leem: rodam juntos (um processo de git custa ~50 ms no Windows).
        var lendoRefs = git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--absolute-git-dir").Argumento("HEAD"), cancelar);
        var lendoIndice = git.ExecutarAsync(Comando(repo, "ls-files").Opcao("--unmerged").Opcao("-z").Caminhos([arquivo]), cancelar);
        var (refs, indice) = (await lendoRefs, await lendoIndice);
        if (!refs.EhOk) return Resultado.Falha<EstadoDoConflito>(refs.Erro);
        var linhas = refs.Valor.Linhas();
        if (linhas.Count != 2) return Resultado.Falha<EstadoDoConflito>(Mudou);

        if (!indice.EhOk) return Resultado.Falha<EstadoDoConflito>(indice.Erro);
        if (indice.Valor.Saida.Length == 0) return Resultado.Falha<EstadoDoConflito>(Mudou);

        try
        {
            var caminho = CaminhoDe(repo, arquivo);
            var contexto = await ContextoAsync(linhas[0], linhas[1], cancelar);
            return Resultado.Ok(new EstadoDoConflito(caminho, contexto, indice.Valor.Texto, await LerSeExisteAsync(caminho, cancelar)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Resultado.Falha<EstadoDoConflito>(Mensagens.Formatar("ConflitoNaoConferiu", arquivo), e.Message);
        }
    }

    public static GitArgs Comando(string repo, string comando) => Git.Em(repo).Opcao("--literal-pathspecs").Comando(comando);

    /// <summary>Commit imutável do snapshot usado para carregar os estágios, mesmo se a referência tiver mudado depois.</summary>
    internal static string? CommitDe(EstadoDoConflito estado, string? referencia)
    {
        if (referencia is null) return null;
        var campos = estado.Repositorio.Split('\0');
        var indice = Array.IndexOf(_referenciasDaOperacao, referencia) + 2;
        var hash = referencia == "HEAD" ? campos[1] :
            indice < 2 || campos[indice] == "-" ? "" : System.Text.Encoding.ASCII.GetString(Convert.FromHexString(campos[indice])).Trim();
        return hash.Length is 40 or 64 && hash.All(char.IsAsciiHexDigit) ? hash : null;
    }

    static async Task<string> ContextoAsync(string pastaGit, string head, CancellationToken cancelar)
    {
        var valores = new List<string> { pastaGit, head };
        foreach (var referencia in _referenciasDaOperacao)
        {
            var bytes = await LerSeExisteAsync(Path.Combine(pastaGit, referencia), cancelar);
            valores.Add(bytes is null ? "-" : Convert.ToHexString(bytes));
        }
        return string.Join('\0', valores);
    }

    static string CaminhoDe(string repo, string arquivo)
    {
        var raiz = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo));
        var caminho = Path.GetFullPath(arquivo, raiz);
        var relativo = Path.GetRelativePath(raiz, caminho);
        if (relativo == "." || Path.IsPathRooted(relativo) ||
            relativo.Split(Path.DirectorySeparatorChar).Any(p => p is ".." || p.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            throw new IOException(Mensagens.Ler("ArquivoForaDaArea"));

        for (string? local = caminho; local is not null && local != raiz; local = Path.GetDirectoryName(local))
        {
            var atributos = AtributosSeExiste(local);
            if (atributos?.HasFlag(FileAttributes.ReparsePoint) == true)
                throw new IOException(Mensagens.Ler("CaminhoAtravessaLink"));
        }
        return caminho;
    }

    static FileAttributes? AtributosSeExiste(string caminho)
    {
        try { return File.GetAttributes(caminho); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    static async Task<byte[]?> LerSeExisteAsync(string caminho, CancellationToken cancelar)
    {
        try { return await File.ReadAllBytesAsync(caminho, cancelar); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
}
