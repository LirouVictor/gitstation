using GitStation.Core.Repos;

namespace GitStation.Core.Historico;

public sealed record EntradaDaArvore(string Nome, string Caminho, string Objeto, string Tipo)
{
    public bool Pasta => Tipo == "tree";
    public bool Arquivo => Tipo == "blob";
    public string Rotulo => Pasta ? Nome + "/" : Tipo == "commit" ? Nome + " (submódulo)" : Nome;
}

public sealed record EntradaDoReflog(string Hash, string Seletor, string Descricao)
{
    public string Rotulo => $"{Seletor}  {Hash[..Math.Min(10, Hash.Length)]}  {Descricao}";
}

public sealed record LinhaDeConsultaDeArquivo(string Hash, string Rotulo);

public sealed class ExploradorGit(IGit git)
{
    public async Task<Resultado<string>> ResolverAsync(string repo, string revisao)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options").Argumento(revisao + "^{commit}"));
        return saida.Mapear(s => s.Texto.Trim());
    }

    public async Task<Resultado<IReadOnlyList<EntradaDaArvore>>> ListarAsync(string repo, string arvore, string pasta)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("ls-tree").Opcao("-z").Opcao("--end-of-options").Argumento(arvore));
        return saida.Mapear<IReadOnlyList<EntradaDaArvore>>(s => s.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(linha =>
            {
                var tab = linha.IndexOf('\t');
                var partes = linha[..tab].Split(' ');
                var nome = linha[(tab + 1)..];
                return new EntradaDaArvore(nome, pasta + nome, partes[2], partes[1]);
            }).OrderByDescending(e => e.Pasta).ThenBy(e => e.Nome, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>
    /// Todos os arquivos do commit, com o caminho inteiro (busca de arquivo do Explorador). Só arquivos: pastas e submódulos
    /// ficam de fora. Em ordem de caminho, como o git devolve.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<EntradaDaArvore>>> ListarArquivosAsync(string repo, string commit)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("ls-tree").Opcao("-r").Opcao("-z").Opcao("--full-tree").Opcao("--end-of-options").Argumento(commit));
        return saida.Mapear<IReadOnlyList<EntradaDaArvore>>(s => [.. s.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(linha =>
            {
                var tab = linha.IndexOf('\t');
                var partes = linha[..tab].Split(' ');
                var caminho = linha[(tab + 1)..];
                return new EntradaDaArvore(caminho[(caminho.LastIndexOf('/') + 1)..], caminho, partes[2], partes[1]);
            })
            .Where(e => e.Arquivo)]);
    }

    public async Task<Resultado<byte[]>> LerArquivoAsync(string repo, EntradaDaArvore arquivo)
    {
        var comando = Git.Em(repo).Comando("cat-file");
        var tamanho = await git.ExecutarAsync(comando.Opcao("-s").Argumento(arquivo.Objeto));
        if (!tamanho.EhOk) return Resultado.Falha<byte[]>(tamanho.Erro);
        if (!long.TryParse(tamanho.Valor.Texto, out var bytes) || bytes > 8 * 1024 * 1024)
            return Resultado.Falha<byte[]>("Arquivo grande demais para prévia.");
        return (await git.ExecutarAsync(comando.Argumento("blob").Argumento(arquivo.Objeto))).Mapear(s => s.Saida);
    }

    public Task<Resultado<IReadOnlyList<LinhaDeConsultaDeArquivo>>> HistoricoAsync(string repo, string commit, string caminho) =>
        LerConsultaAsync(Git.Em(repo).Config("core.literalPathspecs", "true")
            .Comando("log").Opcao("--follow").Opcao("-100").Opcao("--format=%H %h  %as  %an  %s").Argumento(commit).Caminhos([caminho]), blame: false);

    public Task<Resultado<IReadOnlyList<LinhaDeConsultaDeArquivo>>> BlameAsync(string repo, string commit, string caminho) =>
        LerConsultaAsync(Git.Em(repo).Comando("blame").Opcao("--root").Opcao("-l").Opcao("--date=short").Argumento(commit).Caminhos([caminho]), blame: true);

    async Task<Resultado<IReadOnlyList<LinhaDeConsultaDeArquivo>>> LerConsultaAsync(GitArgs args, bool blame)
    {
        var resultado = await git.ExecutarAsync(args);
        return resultado.Mapear<IReadOnlyList<LinhaDeConsultaDeArquivo>>(saida => saida.Linhas().Select(linha =>
        {
            var separador = linha.IndexOf(' ');
            return separador < 10 ? new LinhaDeConsultaDeArquivo("", linha)
                : new(linha[..separador], blame ? linha[..10] + linha[separador..] : linha[(separador + 1)..]);
        }).ToArray());
    }

    public async Task<Resultado<IReadOnlyList<EntradaDoReflog>>> ReflogAsync(string repo)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("reflog").Opcao("-200").Opcao("-z").Opcao("--format=%H%x00%gd%x00%gs"));
        return saida.Mapear<IReadOnlyList<EntradaDoReflog>>(s =>
        {
            var campos = s.Texto.Split('\0');
            var entradas = new List<EntradaDoReflog>();
            for (var i = 0; i + 2 < campos.Length; i += 3)
                entradas.Add(new(campos[i], campos[i + 1], campos[i + 2]));
            return entradas;
        });
    }

    public Task<Resultado<SaidaProcesso>> CriarBranchAsync(string repo, string nome, string hash) =>
        git.ExecutarAsync(Git.Em(repo).Comando("branch").Opcao("--").Argumento(nome).Argumento(hash));
}
