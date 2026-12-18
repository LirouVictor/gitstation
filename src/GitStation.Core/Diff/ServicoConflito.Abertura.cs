namespace GitStation.Core.Diff;

/// <summary>O que abrir para um arquivo em conflito: o texto no editor ou a escolha de quem fica (binário, excluído de um lado).</summary>
public abstract record AberturaDoConflito
{
    public sealed record Texto(ArquivoEmConflito Arquivo) : AberturaDoConflito;

    public sealed record Escolha(EscolhaDeConflito Previa) : AberturaDoConflito;
}

/// <summary>
/// Abertura de um arquivo em conflito em duas rodadas de git (cada processo custa ~50 ms no Windows): o estado junto com os três
/// estágios e, depois, os atributos dos marcadores junto com a revalidação. Os lados mudam só com a operação e ficam guardados.
/// </summary>
public sealed partial class ServicoConflito
{
    sealed record Leitura(EstadoDoConflito Antes, byte[]? Atual, byte[]? Entrando, byte[]? Origem, LadosConflito Lados);

    (string Chave, LadosConflito Lados)? _ultimosLados;

    /// <summary>Troca de arquivo no editor: uma leitura só serve para classificar e para carregar.</summary>
    public async Task<Resultado<AberturaDoConflito>> AbrirAsync(string repo, ArquivoAlterado arquivo, CancellationToken cancelar = default)
    {
        var leitura = await LerAsync(repo, arquivo.Caminho, cancelar);
        if (!leitura.EhOk) return Resultado.Falha<AberturaDoConflito>(leitura.Erro);
        var l = leitura.Valor;
        if (Classificar(arquivo, l) == FormaDeResolver.Texto)
            return (await MontarAsync(repo, arquivo.Caminho, l, cancelar)).Mapear<AberturaDoConflito>(a => new AberturaDoConflito.Texto(a));
        return (await EscolhaAsync(repo, arquivo, l, cancelar)).Mapear<AberturaDoConflito>(e => new AberturaDoConflito.Escolha(e));
    }

    internal static FormaDeResolver Classificar(string codigo, byte[]? atual, byte[]? entrando) => codigo switch
    {
        "DD" => FormaDeResolver.Excluir,
        not ("UU" or "AA") => FormaDeResolver.ManterOuExcluir,
        _ => Codificacoes.Binario(atual ?? []) || Codificacoes.Binario(entrando ?? []) ? FormaDeResolver.EscolherLado : FormaDeResolver.Texto,
    };

    static FormaDeResolver Classificar(ArquivoAlterado arquivo, Leitura l)
    {
        var forma = Classificar(arquivo.CodigoStatus, l.Atual, l.Entrando);
        return forma == FormaDeResolver.Texto && (l.Antes.Conteudo is not { } bytes || Codificacoes.Binario(bytes))
            ? FormaDeResolver.ManterOuExcluir : forma;
    }

    // Estado, estágios (um cat-file só) e, na primeira vez, os lados correm juntos. O conteúdo vale se os ids dos estágios
    // batem com o índice do estado; a revalidação no fim compara esse estado com o de depois.
    async Task<Resultado<Leitura>> LerAsync(string repo, string arquivo, CancellationToken cancelar)
    {
        if (!EstagiosDoConflito.PodeLerEmLote(arquivo)) return await LerEmSerieAsync(repo, arquivo, cancelar);
        var lendoEstado = _estado.LerAsync(repo, arquivo, cancelar);
        var lendoEstagios = git.ExecutarBrutoAsync(EstagiosDoConflito.Comando(repo, arquivo), cancelar);
        var lendoLados = _ultimosLados is { } guardado && guardado.Chave.StartsWith(repo + '\0', StringComparison.Ordinal) ? null : _lados.LerAsync(repo, cancelar);
        var (antes, saida) = (await lendoEstado, await lendoEstagios);
        var ladosLidos = lendoLados is null ? null : await lendoLados;
        if (cancelar.IsCancellationRequested) return Resultado.Falha<Leitura>(Erro.Cancelado);
        if (!antes.EhOk) return Resultado.Falha<Leitura>(antes.Erro);
        var estagios = saida.Sucesso ? EstagiosDoConflito.Ler(saida.Saida) : null;
        if (estagios is null || !EstagiosDoConflito.Conferem(antes.Valor.Indice, estagios)) return Resultado.Falha<Leitura>(LeitorDoEstadoDoConflito.Mudou);
        var lados = await LadosAsync(repo, antes.Valor, ladosLidos, cancelar);
        return cancelar.IsCancellationRequested ? Resultado.Falha<Leitura>(Erro.Cancelado)
            : Resultado.Ok(new Leitura(antes.Valor, estagios[1].Conteudo, estagios[2].Conteudo, estagios[0].Conteudo, lados));
    }

    async Task<Resultado<Leitura>> LerEmSerieAsync(string repo, string arquivo, CancellationToken cancelar)
    {
        var antes = await _estado.LerAsync(repo, arquivo, cancelar);
        if (!antes.EhOk) return Resultado.Falha<Leitura>(antes.Erro);
        var conteudo = await Task.WhenAll(EstagioAsync(repo, 1, arquivo, cancelar), EstagioAsync(repo, 2, arquivo, cancelar), EstagioAsync(repo, 3, arquivo, cancelar));
        var lados = await LadosAsync(repo, antes.Valor, null, cancelar);
        return cancelar.IsCancellationRequested ? Resultado.Falha<Leitura>(Erro.Cancelado)
            : Resultado.Ok(new Leitura(antes.Valor, conteudo[1], conteudo[2], conteudo[0], lados));
    }

    // A chave é o contexto do estado (pasta .git, HEAD e as referências da operação): outra operação, outra leitura.
    async Task<LadosConflito> LadosAsync(string repo, EstadoDoConflito estado, LadosConflito? lidos, CancellationToken cancelar)
    {
        var chave = repo + '\0' + estado.Repositorio;
        if (_ultimosLados is { } guardado && guardado.Chave == chave) return guardado.Lados;
        var lados = lidos ?? await _lados.LerAsync(repo, cancelar);
        if (!cancelar.IsCancellationRequested) _ultimosLados = (chave, lados);
        return lados;
    }

    async Task<Resultado<ArquivoEmConflito>> MontarAsync(string repo, string arquivo, Leitura l, CancellationToken cancelar)
    {
        if (l.Antes.Conteudo is not { } bytes || Codificacoes.Binario(bytes))
            return Resultado.Falha<ArquivoEmConflito>(LeitorDoEstadoDoConflito.Mudou);

        var lendoAtributo = git.ExecutarAsync(LeitorDoEstadoDoConflito.Comando(repo, "check-attr").Opcao("-z")
            .Argumento("conflict-marker-size").Caminhos([arquivo]), cancelar);
        var revalidando = RevalidarAsync(repo, arquivo, l.Antes, cancelar);
        var (atributo, erro) = (await lendoAtributo, await revalidando);
        if (erro is not null) return Resultado.Falha<ArquivoEmConflito>(erro);
        if (!atributo.EhOk) return Resultado.Falha<ArquivoEmConflito>(atributo.Erro);

        var (a, e, b) = (ArquivoTexto.De(l.Atual ?? []), ArquivoTexto.De(l.Entrando ?? []), ArquivoTexto.De(l.Origem ?? []));
        var atualNoDisco = ArquivoTexto.De(bytes);
        var juncao = JuncaoConflito.Ler(atualNoDisco.Linhas, TamanhoDoMarcador(atributo.Valor.Texto));
        if (l.Origem is not null && !Codificacoes.Binario(l.Origem))
            juncao = JuncaoSvn.Refinar(juncao, b, a, e);
        var alteracoes = l.Lados.Operacao == "cherry-pick" && l.Entrando is not null && !Codificacoes.Binario(l.Origem ?? [])
            ? new AlteracoesDoCommitEmConflito(l.Origem is null ? null : b, e) : null;
        return Resultado.Ok(new ArquivoEmConflito(arquivo, a.Linhas, e.Linhas, b.Linhas, juncao, FormatoArquivo.De(atualNoDisco), l.Lados)
        {
            Estado = l.Antes,
            AlteracoesDoCommit = alteracoes,
            BaseTextual = !Codificacoes.Binario(l.Origem ?? []),
        });
    }

    static int TamanhoDoMarcador(string saida)
    {
        var campos = saida.Split('\0');
        return campos.Length == 4 && int.TryParse(campos[2], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var valor) && valor > 0 ? valor : JuncaoConflito.TamanhoDoMarcador;
    }

    async Task<Resultado<EscolhaDeConflito>> EscolhaAsync(string repo, ArquivoAlterado arquivo, Leitura l, CancellationToken cancelar)
    {
        var forma = Classificar(arquivo, l);
        var erro = await RevalidarAsync(repo, arquivo.Caminho, l.Antes, cancelar);
        return erro is not null ? Resultado.Falha<EscolhaDeConflito>(erro)
            : Resultado.Ok(new EscolhaDeConflito(arquivo, forma, l.Lados) { Estado = l.Antes });
    }
}
