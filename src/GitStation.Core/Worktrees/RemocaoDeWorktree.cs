using System.Globalization;
using GitStation.Core.Estado;

namespace GitStation.Core.Worktrees;

/// <param name="Repo">Repositório principal (de onde roda o <c>git worktree remove</c>).</param>
/// <param name="Status">Saída do <c>status --porcelain</c> na prévia, para revalidar na hora de remover.</param>
/// <param name="CommitsNaoEnviados">À frente do upstream; sem upstream, os que só existem nesta branch.</param>
/// <param name="CommitsSoNela">Commits da branch que nenhuma outra branch ou remota tem: se a branch sair, vão para o backup.</param>
/// <param name="Operacao">Merge, rebase, cherry-pick ou revert pela metade; vazio se não há.</param>
public sealed record PreviaDaRemocao(string Repo, WorktreeGit Worktree, string Status, IReadOnlyList<ArquivoDaWorktree> Arquivos,
    int CommitsNaoEnviados, int CommitsSoNela, string Upstream, string Operacao)
{
    public int Alterados => Arquivos.Count(a => a.Situacao != "?");

    public int NaoVersionados => Arquivos.Count(a => a.Situacao == "?");

    public bool TemAlteracoes => Arquivos.Count > 0;

    public string Branch => Worktree.Branch;
}

public enum DestinoDasAlteracoes { Stash, Descartar }

/// <param name="ExcluirBranch">Exclui também a branch local; commits que só ela tem ficam antes em <c>backup/worktree-&lt;nome&gt;</c>, só local.</param>
public sealed record OpcoesDeRemocao(DestinoDasAlteracoes Destino = DestinoDasAlteracoes.Stash, bool ExcluirBranch = false);

/// <param name="Stash">Mensagem do stash criado; vazio se não houve.</param>
/// <param name="Backup">Branch de backup criada; vazio se não houve.</param>
public sealed record WorktreeRemovida(string Pasta, string Stash, string Backup, bool BranchExcluida);

/// <summary>
/// Remover uma worktree vinculada: a prévia mostra o que há na pasta (alterados, não versionados, commits não enviados, operação
/// pela metade). Na execução tudo é lido de novo e, se mudou desde a prévia, nada é feito. As alterações vão para um stash do
/// repositório ("worktree &lt;nome&gt;") ou são descartadas com <c>--force</c>.
/// </summary>
public sealed class RemocaoDeWorktree(IGit git, GitAvancado avancado, LeitorDeWorktrees leitor)
{
    public async Task<Resultado<PreviaDaRemocao>> PreverAsync(string repo, string pasta, CancellationToken cancelar = default)
    {
        var lista = await avancado.WorktreesAsync(repo, cancelar);
        if (!lista.EhOk) return Resultado.Falha<PreviaDaRemocao>(lista.Erro);
        var alvo = lista.Valor.FirstOrDefault(w => !w.Principal && GitAvancado.MesmaPasta(w.Caminho, pasta));
        if (alvo is null) return Falha(Mensagens.Ler("WorktreeEscolha"));
        var principal = lista.Valor[0].Caminho;
        if (alvo.Prunavel || !Directory.Exists(alvo.Caminho))
            return Resultado.Ok(new PreviaDaRemocao(principal, alvo, "", [], 0, 0, "", ""));
        var status = await git.ExecutarBrutoAsync(Git.Em(alvo.Caminho).Comando("status").Opcao("--porcelain").Opcao("-z").Opcao("--untracked-files=all"), cancelar);
        if (!status.Sucesso) return Falha(Mensagens.Ler("EstadoNaoLeuStatus"));
        var arquivos = await leitor.ArquivosAsync(alvo.Caminho, cancelar);
        var (naoEnviados, soNela, upstream) = alvo.Branch.Length == 0 ? (0, 0, "") : await CommitsAsync(alvo.Caminho, alvo.Branch, cancelar);
        return Resultado.Ok(new PreviaDaRemocao(principal, alvo, status.Texto, arquivos, naoEnviados, soNela, upstream,
            OperacaoEmAndamento.Detectar(alvo.Caminho)));
    }

    public async Task<Resultado<WorktreeRemovida>> RemoverAsync(PreviaDaRemocao previa, OpcoesDeRemocao opcoes, CancellationToken cancelar = default)
    {
        var atual = await PreverAsync(previa.Repo, previa.Worktree.Caminho, cancelar);
        if (!atual.EhOk) return Resultado.Falha<WorktreeRemovida>(atual.Erro);
        if (Mudancas(previa, atual.Valor) is { Count: > 0 } mudancas)
            return Resultado.Falha<WorktreeRemovida>(new Erro(Mensagens.Ler("WorktreeMudouDesdeAPrevia"), string.Join("; ", mudancas)));
        var w = atual.Valor.Worktree;
        if (w.Bloqueada) return Resultado.Falha<WorktreeRemovida>(new Erro(Mensagens.Ler("WorktreeBloqueadaNaoRemove"), w.MotivoDoBloqueio));
        var guardar = opcoes.Destino == DestinoDasAlteracoes.Stash && atual.Valor.TemAlteracoes;
        if (guardar && atual.Valor.Operacao.Length > 0)
            return Resultado.Falha<WorktreeRemovida>(new Erro(Mensagens.Formatar("WorktreeOperacaoPelaMetade", atual.Valor.Operacao)));

        var stash = "";
        if (guardar)
        {
            stash = Mensagens.Formatar("WorktreeMensagemDoStash", w.Nome);
            var guardou = await git.ExecutarAsync(Git.Em(w.Caminho).Comando("stash").Argumento("push").Opcao("--include-untracked").Opcao("-m", stash), cancelar);
            if (!guardou.EhOk) return Resultado.Falha<WorktreeRemovida>(guardou.Erro);
        }

        var remover = Git.Em(previa.Repo).Comando("worktree").Argumento("remove");
        if (opcoes.Destino == DestinoDasAlteracoes.Descartar || atual.Valor.Operacao.Length > 0) remover = remover.Opcao("--force");
        if (w.Prunavel)
            remover = Git.Em(previa.Repo).Comando("worktree").Argumento("prune");
        var removeu = await git.ExecutarAsync(w.Prunavel ? remover : remover.Opcao("--").Argumento(w.Caminho), cancelar);
        if (!removeu.EhOk) return Resultado.Falha<WorktreeRemovida>(removeu.Erro);

        if (!opcoes.ExcluirBranch || w.Branch.Length == 0) return Resultado.Ok(new WorktreeRemovida(w.Caminho, stash, "", false));
        var backup = "";
        if (atual.Valor.CommitsSoNela > 0)
        {
            backup = await NomeDoBackupAsync(previa.Repo, w.Nome, cancelar);
            var criou = await git.ExecutarAsync(Git.Em(previa.Repo).Comando("branch").Opcao("--end-of-options").Argumento(backup).Argumento(w.Hash), cancelar);
            if (!criou.EhOk) return Resultado.Falha<WorktreeRemovida>(new Erro(Mensagens.Ler("WorktreeBackupNaoCriado"), criou.Erro.ToString()));
        }
        var excluiu = await git.ExecutarAsync(Git.Em(previa.Repo).Comando("branch").Opcao("-D").Opcao("--end-of-options").Argumento(w.Branch), cancelar);
        if (!excluiu.EhOk) return Resultado.Falha<WorktreeRemovida>(new Erro(Mensagens.Ler("WorktreeBranchNaoExcluida"), excluiu.Erro.ToString()));
        return Resultado.Ok(new WorktreeRemovida(w.Caminho, stash, backup, true));
    }

    /// <summary>O que mudou desde a prévia (HEAD, branch, pasta, bloqueio); vazio se nada.</summary>
    public static IReadOnlyList<string> Mudancas(PreviaDaRemocao antes, PreviaDaRemocao agora)
    {
        var lista = new List<string>();
        if (antes.Worktree.Hash != agora.Worktree.Hash) lista.Add(Mensagens.Ler("WorktreeMudouHead"));
        if (antes.Worktree.Branch != agora.Worktree.Branch) lista.Add(Mensagens.Ler("WorktreeMudouBranch"));
        if (antes.Status != agora.Status) lista.Add(Mensagens.Ler("WorktreeMudouArquivos"));
        if (antes.Worktree.Bloqueada != agora.Worktree.Bloqueada) lista.Add(Mensagens.Ler("WorktreeMudouBloqueio"));
        if (antes.Operacao != agora.Operacao) lista.Add(Mensagens.Ler("WorktreeMudouOperacao"));
        return lista;
    }

    async Task<(int NaoEnviados, int SoNela, string Upstream)> CommitsAsync(string pasta, string branch, CancellationToken cancelar)
    {
        var upstream = await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("rev-parse").Opcao("--abbrev-ref").Opcao("--symbolic-full-name")
            .Opcao("--end-of-options").Argumento($"refs/heads/{branch}@{{upstream}}"), cancelar);
        var nomeDoUpstream = upstream.Sucesso ? upstream.PrimeiraLinha().Trim() : "";
        // Sem prefixo refs/heads/ no --exclude: com ele nada é excluído (ver RESTRICOES.md).
        var soNela = await ContarAsync(Git.Em(pasta).Comando("rev-list").Opcao("--count").Opcao("--not").Opcao("--exclude=" + branch)
            .Opcao("--branches").Opcao("--remotes").Opcao("--not").Opcao("--end-of-options").Argumento("refs/heads/" + branch), cancelar);
        var naoEnviados = nomeDoUpstream.Length == 0 ? soNela
            : await ContarAsync(Git.Em(pasta).Comando("rev-list").Opcao("--count").Opcao("--end-of-options").Argumento($"{nomeDoUpstream}..refs/heads/{branch}"), cancelar);
        return (naoEnviados, soNela, nomeDoUpstream);
    }

    async Task<int> ContarAsync(GitArgs args, CancellationToken cancelar)
    {
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        return saida.Sucesso && int.TryParse(saida.PrimeiraLinha().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    async Task<string> NomeDoBackupAsync(string repo, string nome, CancellationToken cancelar)
    {
        var baseDoNome = "backup/worktree-" + CriacaoDeWorktree.NomeDaPasta(nome);
        for (var i = 1; ; i++)
        {
            var candidato = i == 1 ? baseDoNome : $"{baseDoNome}-{i}";
            var existe = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("show-ref").Opcao("--verify").Opcao("--quiet").Argumento("refs/heads/" + candidato), cancelar);
            if (!existe.Sucesso) return candidato;
        }
    }

    /// <summary>Registros cuja pasta não existe mais (o git os marca como <c>prunable</c>).</summary>
    public async Task<Resultado<IReadOnlyList<WorktreeGit>>> SemPastaAsync(string repo, CancellationToken cancelar = default)
    {
        var lista = await avancado.WorktreesAsync(repo, cancelar);
        return lista.Mapear<IReadOnlyList<WorktreeGit>>(l => [.. l.Where(w => !w.Principal && w.Prunavel)]);
    }

    /// <summary><c>git worktree prune</c>, só se os registros sem pasta ainda são os da prévia. Bloqueados não saem (o git os mantém).</summary>
    public async Task<Resultado<SaidaProcesso>> LimparRegistrosAsync(string repo, IReadOnlyList<WorktreeGit> previa, CancellationToken cancelar = default)
    {
        var atuais = await SemPastaAsync(repo, cancelar);
        if (!atuais.EhOk) return Resultado.Falha<SaidaProcesso>(atuais.Erro);
        static string Chave(IEnumerable<WorktreeGit> l) => string.Join('|', l.Select(w => w.Caminho).Order(StringComparer.OrdinalIgnoreCase));
        if (Chave(atuais.Valor) != Chave(previa)) return Resultado.Falha<SaidaProcesso>(new Erro(Mensagens.Ler("WorktreeMudouDesdeAPrevia")));
        if (previa.Count == 0) return Resultado.Falha<SaidaProcesso>(new Erro(Mensagens.Ler("WorktreeNadaParaLimpar")));
        return await git.ExecutarAsync(Git.Em(repo).Comando("worktree").Argumento("prune").Opcao("--verbose"), cancelar);
    }

    static Resultado<PreviaDaRemocao> Falha(string causa) => Resultado.Falha<PreviaDaRemocao>(new Erro(causa));
}
