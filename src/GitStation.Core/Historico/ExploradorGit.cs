using GitStation.Core.Repos;

namespace GitStation.Core.Historico;

public sealed record EntradaDaArvore(string Nome, string Caminho, string Objeto, string Tipo)
{
    public bool Pasta => Tipo == "tree";
    public bool Arquivo => Tipo == "blob";
    public string Rotulo => Pasta ? Nome + "/" : Tipo == "commit" ? Mensagens.Formatar("Submodulo", Nome) : Nome;
}

public sealed record EntradaDoReflog(string Hash, string Seletor, string Descricao, DateTimeOffset? Data = null)
{
    public string Rotulo => $"{Seletor}  {Hash[..Math.Min(10, Hash.Length)]}  {Descricao}";
    public string Tipo => Descricao.Split([':', '('], 2)[0].Trim();
}

public sealed partial class ExploradorGit(IGit git)
{
    public Task<Resultado<string>> ResolverAsync(string repo, string revisao) => ResolverComCancelamentoAsync(repo, revisao, CancellationToken.None);

    internal async Task<Resultado<string>> ResolverComCancelamentoAsync(string repo, string revisao, CancellationToken cancelar)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--end-of-options").Argumento(revisao + "^{commit}"), cancelar);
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
    public async Task<Resultado<IReadOnlyList<EntradaDaArvore>>> ListarArquivosAsync(string repo, string commit, CancellationToken cancelar = default)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("ls-tree").Opcao("-r").Opcao("-z").Opcao("--full-tree").Opcao("--end-of-options").Argumento(commit), cancelar);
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

    public async Task<Resultado<byte[]>> LerArquivoAsync(string repo, EntradaDaArvore arquivo, CancellationToken cancelar = default)
    {
        var comando = Git.Em(repo).Comando("cat-file");
        var tamanho = await git.ExecutarAsync(comando.Opcao("-s").Argumento(arquivo.Objeto), cancelar);
        if (!tamanho.EhOk) return Resultado.Falha<byte[]>(tamanho.Erro);
        if (!long.TryParse(tamanho.Valor.Texto, out var bytes) || bytes > 8 * 1024 * 1024)
            return Resultado.Falha<byte[]>(Mensagens.Ler("ArquivoGrandeParaPrevia"));
        cancelar.ThrowIfCancellationRequested();
        return (await git.ExecutarAsync(comando.Argumento("blob").Argumento(arquivo.Objeto), cancelar)).Mapear(s => s.Saida);
    }

    public async Task<Resultado<IReadOnlyList<EntradaDoReflog>>> ReflogAsync(string repo)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("reflog").Opcao("-200").Opcao("-z")
            .Opcao("--date=iso-strict").Opcao("--format=%H%x00%gd%x00%gs"));
        return saida.Mapear<IReadOnlyList<EntradaDoReflog>>(s =>
        {
            var campos = s.Texto.Split('\0');
            var entradas = new List<EntradaDoReflog>();
            for (var i = 0; i + 2 < campos.Length; i += 3)
            {
                var seletorComData = campos[i + 1];
                var inicio = seletorComData.IndexOf('@') + 2;
                var data = inicio < seletorComData.Length && DateTimeOffset.TryParse(
                    seletorComData.AsSpan(inicio, seletorComData.Length - inicio - 1),
                    System.Globalization.CultureInfo.InvariantCulture, out var instante) ? instante : (DateTimeOffset?)null;
                entradas.Add(new(campos[i], $"HEAD@{{{entradas.Count}}}", campos[i + 2], data));
            }
            return entradas;
        });
    }

    public Task<Resultado<SaidaProcesso>> CriarBranchAsync(string repo, string nome, string hash) =>
        git.ExecutarAsync(Git.Em(repo).Comando("branch").Opcao("--").Argumento(nome).Argumento(hash));
}
