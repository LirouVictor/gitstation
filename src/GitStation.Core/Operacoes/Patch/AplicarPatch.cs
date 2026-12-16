namespace GitStation.Core.Operacoes.Patch;

public sealed record OpcoesDeAplicarPatch(Projeto Projeto, byte[] Patch, PreviaDoPatch Previa);

/// <param name="Commits">Commits criados pelo <c>git am</c>.</param>
public sealed record ResultadoDeAplicarPatch(int Arquivos, int Commits);

/// <summary>
/// Aplica um patch num projeto (ou worktree): <c>git apply</c> no destino escolhido; se só encaixa em 3 vias, <c>--3way</c>
/// e o conflito vai para a decisão de conflito. Com autor e mensagem (format-patch), <c>git am --3way</c>. Nunca gera <c>.rej</c>.
/// </summary>
public sealed partial class AplicarPatch(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas,
    LeitorDePatch leitor, IResolvedorDeConflitos resolvedor)
    : OperacaoEmLote<OpcoesDeAplicarPatch, ResultadoDeAplicarPatch>(projetos, dialogos, progresso)
{
    /// <summary>Marca, na pasta .git, que o conflito é de um patch (sem ela, o editor de conflito chamaria o lado de "stash").</summary>
    public const string MarcaDoConflito = "GITSTATION_PATCH";

    public override string Id => "git.aplicar-patch";

    public override string Nome => Mensagens.Ler("PatchNome");

    public override IReadOnlyList<Projeto> ProjetosAlvo(OpcoesDeAplicarPatch opcoes) => [opcoes.Projeto];

    protected override async Task<ResultadoDoProjeto<ResultadoDeAplicarPatch>> ExecutarEmProjeto(Projeto projeto, OpcoesDeAplicarPatch opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var previa = opcoes.Previa;
        if (!previa.PodeAplicar) return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(previa.Impedimento ?? Mensagens.Ler("PatchNaoEncaixa"), previa.Detalhe);
        if (await consultas.OperacaoEmAndamentoAsync(repo, cancelar) is { Length: > 0 } andamento)
            return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Formatar("PatchOperacaoEmAndamento", andamento));
        if (await leitor.EstadoAsync(repo, previa.Caminhos, cancelar) != (previa.Head, previa.Estado))
            return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Ler("PatchRepositorioMudou"), null, Mensagens.Ler("PatchConfiraDeNovo"));

        using var arquivo = ArquivoTemporario.Com(opcoes.Patch);
        if (previa.ComoCommit) return await ComCommitAsync(projeto, previa, arquivo.Caminho, cancelar);
        if (previa.Modo == ModoDoPatch.TresVias) return await EmTresViasAsync(projeto, previa, arquivo.Caminho, cancelar);

        var aplicou = await git.ExecutarAsync(LeitorDePatch.Aplicar(repo, arquivo.Caminho, LeitorDePatch.Opcoes(previa.Destino, false)), cancelar);
        return aplicou.EhOk ? Pronto(previa, 0, Mensagens.Ler("PatchAplicado")) : ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(aplicou.Erro);
    }

    static ResultadoDoProjeto<ResultadoDeAplicarPatch> Pronto(PreviaDoPatch previa, int commits, string como) =>
        ResultadoDoProjeto<ResultadoDeAplicarPatch>.Ok(new(previa.Arquivos.Count, commits),
            Mensagens.Formatar("PatchResultado", como, Plural.De(previa.Arquivos.Count, "Arquivos")));

    /// <summary>
    /// O <c>--3way</c> mexe também no staging. O estado anterior do índice (uma árvore, de <c>write-tree</c>) permite desfazer
    /// tudo ao abortar e, no destino "só a pasta", devolver o staging dos arquivos do patch como estava.
    /// </summary>
    async Task<ResultadoDoProjeto<ResultadoDeAplicarPatch>> EmTresViasAsync(Projeto projeto, PreviaDoPatch previa, string arquivo, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var arvore = await git.ExecutarAsync(Git.Em(repo).Comando("write-tree"), cancelar);
        if (!arvore.EhOk) return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(arvore.Erro);
        var antes = arvore.Valor.PrimeiraLinha().Trim();
        var opcoes = previa.Destino == DestinoDoPatch.PastaEStaging ? new[] { "--index" } : [];
        var aplicou = await git.ExecutarBrutoAsync(LeitorDePatch.Aplicar(repo, arquivo, [.. opcoes, "--3way"]), cancelar);
        if (aplicou.Sucesso) return await ConcluirTresViasAsync(projeto, previa, antes, Mensagens.Ler("PatchAplicadoEmTresVias"), cancelar);
        if (!await consultas.TemConflitoAsync(repo, cancelar))
            return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Ler("PatchNaoAplicou"), aplicou.TextoErro.Trim());

        var marca = await MarcarAsync(repo, Assunto(previa), cancelar);
        try
        {
            string? aviso = null;
            while (true)
            {
                cancelar.ThrowIfCancellationRequested();
                var decisao = await resolvedor.DecidirAsync(await ConflitoAsync(projeto, Mensagens.Ler("PatchConflitoDescricao"), aviso, false, cancelar), cancelar);
                if (decisao == DecisaoDeConflito.Pausar)
                    return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Aviso(Mensagens.Ler("PatchConflitosParaDepois")) with { InterromperLote = true };
                if (decisao != DecisaoDeConflito.Continuar)
                {
                    var desfez = await RestaurarAsync(repo, antes, previa.Caminhos, pasta: true, cancelar);
                    return desfez.EhOk ? ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Ler("PatchDesfeito"), Mensagens.Ler("PatchDesfeitoExplicacao"))
                        : ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(desfez.Erro);
                }
                if (await consultas.TemConflitoAsync(repo, cancelar))
                {
                    aviso = Mensagens.Ler("AindaHaConflitos");
                    continue;
                }
                return await ConcluirTresViasAsync(projeto, previa, antes, Mensagens.Ler("PatchConflitosResolvidos"), cancelar);
            }
        }
        finally
        {
            Desmarcar(marca);
        }
    }

    async Task<ResultadoDoProjeto<ResultadoDeAplicarPatch>> ConcluirTresViasAsync(Projeto projeto, PreviaDoPatch previa, string antes, string como, CancellationToken cancelar)
    {
        if (previa.Destino == DestinoDoPatch.PastaDeTrabalho)
        {
            var staging = await RestaurarAsync(projeto.Caminho, antes, previa.Caminhos, pasta: false, cancelar);
            if (!staging.EhOk) return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Aviso(Mensagens.Formatar("PatchStagingFicou", staging.Erro.Causa));
        }
        return Pronto(previa, 0, como);
    }

    // Sem --overlay: arquivo que o patch criou e não existe na árvore anterior sai do staging (e da pasta, ao desfazer).
    async Task<Resultado<SaidaProcesso>> RestaurarAsync(string repo, string arvore, IReadOnlyList<string> caminhos, bool pasta, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Opcao("--literal-pathspecs").Comando("restore").Opcao("--source=" + arvore).Opcao("--staged");
        if (pasta) args = args.Opcao("--worktree");
        return await git.ExecutarAsync(args.Caminhos(caminhos), cancelar);
    }

    static string Assunto(PreviaDoPatch previa) => previa.Commit?.Assunto ?? (previa.Arquivos.Count == 1 ? previa.Arquivos[0].Caminho : Plural.De(previa.Arquivos.Count, "Arquivos"));

    async Task<string?> MarcarAsync(string repo, string texto, CancellationToken cancelar)
    {
        var pasta = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--absolute-git-dir"), cancelar)).PrimeiraLinha().Trim();
        if (pasta.Length == 0) return null;
        var marca = Path.Combine(pasta, MarcaDoConflito);
        try
        {
            await File.WriteAllTextAsync(marca, texto, cancelar);
            return marca;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    static void Desmarcar(string? marca)
    {
        if (marca is null) return;
        try { File.Delete(marca); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    async Task<ConflitoDoGit> ConflitoAsync(Projeto projeto, string descricao, string? aviso, bool comoCommit, CancellationToken cancelar) => new(
        comoCommit ? "git am" : Mensagens.Ler("PatchNomeCurto"),
        projeto,
        descricao,
        await consultas.StatusCurtoAsync(projeto.Caminho, cancelar),
        aviso,
        Mensagens.Ler(comoCommit ? "PatchAmContinuar" : "PatchContinuar"),
        Mensagens.Ler(comoCommit ? "PatchAmPular" : "PatchDesfazer"),
        Mensagens.Ler(comoCommit ? "PatchAmAbortar" : "PatchDesfazer"),
        PermitePausar: true) { PermitePular = comoCommit };
}
