namespace GitStation.Core.Diff;

/// <summary>Descartar alterações locais e localizar arquivos novos para excluir, conferindo o status antes.</summary>
public sealed partial class ServicoDiff
{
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
}
