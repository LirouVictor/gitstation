namespace Menage.Core.Diff;

/// <summary>Lê as alterações de um repositório e monta o diff HEAD x pasta de um arquivo. Também restaura arquivos explicitamente selecionados.</summary>
public sealed class ServicoDiff(IGit git)
{
    const long LimiteDeBytes = 32L * 1024 * 1024;

    readonly ConstrutorDiff _construtor = new();

    public async Task<Resultado<IReadOnlyList<ArquivoAlterado>>> ListarAsync(string repo, CancellationToken cancelar = default)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain").Opcao("-z").Opcao("-uall"), cancelar);
        return saida.Mapear<IReadOnlyList<ArquivoAlterado>>(s => OrdenarPorPasta(ArquivoAlterado.LerStatus(s.Texto)));
    }

    public async Task<Resultado<Nada>> DescartarAsync(string repo, ArquivoAlterado arquivo, CancellationToken cancelar = default)
    {
        var andamento = await new ConsultasGit(git).OperacaoEmAndamentoAsync(repo, cancelar);
        if (andamento.Length > 0) return Resultado.Falha<Nada>(andamento, "Conclua ou aborte a operação antes de descartar alterações.");

        var lista = await ListarAsync(repo, cancelar);
        if (!lista.EhOk) return Resultado.Falha<Nada>(lista.Erro);
        if (!lista.Valor.Contains(arquivo)) return Resultado.Falha<Nada>("O status do arquivo mudou. Atualize a lista e tente novamente.");
        if (arquivo.Tipo is TipoAlteracao.Novo or TipoAlteracao.EmConflito)
            return Resultado.Falha<Nada>("Escolha um arquivo rastreado e sem conflito.");
        if (Directory.Exists(Path.Combine(repo, arquivo.Caminho)))
            return Resultado.Falha<Nada>("A ação aceita apenas arquivos.");

        var caminhos = new List<string> { arquivo.Caminho };
        if (arquivo.Antigo is { } antigo)
        {
            var caminhoAntigo = Path.Combine(repo, antigo);
            if (!antigo.Equals(arquivo.Caminho, StringComparison.OrdinalIgnoreCase)
                && (File.Exists(caminhoAntigo) || Directory.Exists(caminhoAntigo)))
                return Resultado.Falha<Nada>("O caminho anterior ao rename está ocupado.");
            caminhos.Add(antigo);
        }

        var comando = Git.Em(repo).Opcao("--literal-pathspecs").Comando("restore")
            .Opcao("--source=HEAD").Opcao("--staged").Opcao("--worktree").Caminhos(caminhos);
        var resultado = await git.ExecutarAsync(comando, cancelar);
        return resultado.EhOk ? Resultado.Ok() : Resultado.Falha<Nada>(resultado.Erro);
    }

    /// <summary>Diff do arquivo inteiro. Novo ou excluído: um dos lados vazio. Renomeado: o lado esquerdo é o caminho antigo no HEAD.</summary>
    public async Task<Resultado<ModeloDiff>> MontarAsync(string repo, ArquivoAlterado arquivo, CancellationToken cancelar = default)
    {
        var antes = await VersaoNoHeadAsync(repo, arquivo.Antigo ?? arquivo.Caminho, cancelar);
        var caminho = Path.Combine(repo, arquivo.Caminho.Replace('/', Path.DirectorySeparatorChar));
        if (TamanhoDe(caminho) > LimiteDeBytes || antes?.LongLength > LimiteDeBytes)
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.MuitoGrande));

        var atual = LerSeExistir(caminho, out var erro);
        if (erro is not null) return Resultado.Falha<ModeloDiff>($"Não foi possível ler {arquivo.Nome}.", erro);
        var (novo, excluido) = (antes is null && atual is not null, atual is null && antes is not null);
        if ((atual is not null && Codificacoes.Binario(atual)) || (antes is not null && Codificacoes.Binario(antes)))
            return Resultado.Ok(ModeloDiff.SemConteudo(SemTexto.Binario, novo, excluido));

        return Resultado.Ok(await Task.Run(
            () => _construtor.Construir(antes is null ? null : ArquivoTexto.De(antes), atual is null ? null : ArquivoTexto.De(atual)), cancelar));
    }

    static List<ArquivoAlterado> OrdenarPorPasta(IEnumerable<ArquivoAlterado> arquivos) =>
        arquivos.OrderBy(a => a.Pasta, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Nome, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Conteúdo como um checkout gravaria (aplica core.autocrlf e .gitattributes). Com o conteúdo cru do HEAD,
    /// todo arquivo de um repositório com autocrlf apareceria com todas as linhas mudando o fim de linha.
    /// </summary>
    async Task<byte[]?> VersaoNoHeadAsync(string repo, string arquivo, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cat-file").Opcao("--filters").Argumento($"HEAD:{arquivo}"), cancelar);
        return saida.Sucesso ? saida.Saida : null;
    }

    static long TamanhoDe(string caminho) => File.Exists(caminho) ? new FileInfo(caminho).Length : 0;

    static byte[]? LerSeExistir(string caminho, out string? erro)
    {
        erro = null;
        if (!File.Exists(caminho)) return null;
        try
        {
            using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[arquivo.Length];
            arquivo.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            erro = e.Message;
            return null;
        }
    }
}
