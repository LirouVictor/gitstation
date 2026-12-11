using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes.CherryPick;

/// <param name="Destino">Texto para mostrar ("alvo (branch local)").</param>
/// <param name="Falha">Por que o projeto não pode receber os commits; nula se pode.</param>
public sealed record PlanoDeCherryPick(Projeto Projeto, string Destino, IReadOnlyList<CommitResumido> Commits, string? Falha = null)
{
    public string? HeadDestacado { get; init; }
}

/// <summary>
/// Acha os commits por nome (mensagem contém o termo, sem diferenciar maiúsculas) que faltam no destino. Compara por patch-id:
/// um commit já aplicado com outro hash, ou repetido em duas branches, não entra de novo.
/// </summary>
public sealed class PreparadorDeCherryPick(ConsultasGit consultas, LeitorDeHistorico historico)
{
    sealed record DestinoResolvido(string? Referencia, string Descricao, string? Falha = null, string? HeadDestacado = null);

    /// <param name="destino">Vazio usa o HEAD atual de cada projeto.</param>
    public async Task<IReadOnlyList<PlanoDeCherryPick>> PrepararAsync(
        IEnumerable<Projeto> projetos, string termo, string destino = "", CancellationToken cancelar = default)
    {
        var planos = new List<PlanoDeCherryPick>();
        foreach (var projeto in projetos)
        {
            if (cancelar.IsCancellationRequested) break;
            await consultas.AtualizarRefsAsync(projeto.Caminho, cancelar);

            var alvo = await ResolverDestinoAsync(projeto.Caminho, destino.Trim(), cancelar);
            planos.Add(alvo.Referencia is null
                ? new(projeto, "", [], alvo.Falha)
                : new(projeto, alvo.Descricao, await CommitsNovosAsync(projeto.Caminho, termo, alvo.Referencia, cancelar))
                {
                    HeadDestacado = alvo.HeadDestacado,
                });
        }

        return planos;
    }

    /// <summary>Plano a partir de commits escolhidos no histórico. O chamador ordena, do mais antigo para o mais novo.</summary>
    /// <param name="mapa">O mapa de branches que a grade do histórico já montou, para não perguntar ao git de novo.</param>
    public async Task<PlanoDeCherryPick> DeCommitsAsync(Projeto projeto, IEnumerable<CommitLinha> commits, string destino = "",
        MapaBranches? mapa = null, CancellationToken cancelar = default)
    {
        var nome = destino.Trim();
        var alvo = nome.Length == 0 ? await ResolverDestinoAtualAsync(projeto.Caminho, cancelar) : new DestinoResolvido(nome, nome);
        if (alvo.Falha is not null) return new(projeto, "", [], alvo.Falha);

        var escolhidos = commits.ToArray();
        var origens = await historico.OndeEstaoAsync(projeto.Caminho, escolhidos.Select(c => c.Hash), mapa, cancelar);
        List<CommitResumido> lista = [.. escolhidos.Select(c => new CommitResumido(c.Hash, c.Curto,
            c.Data.ToString("g", System.Globalization.CultureInfo.CurrentCulture), c.Autor, c.Assunto, origens[c.Hash]))];
        return new(projeto, alvo.Descricao, lista) { HeadDestacado = alvo.HeadDestacado };
    }

    async Task<DestinoResolvido> ResolverDestinoAsync(string repo, string destino, CancellationToken cancelar)
    {
        if (destino.Length == 0) return await ResolverDestinoAtualAsync(repo, cancelar);

        var alvo = await consultas.ResolverCheckoutAsync(repo, destino, cancelar);
        if (alvo is null) return new(null, "", Mensagens.Formatar("CherryPickDestinoNaoExiste", destino));
        if (alvo.Tipo == TipoDeRef.Tag) return new(null, "", Mensagens.Formatar("CherryPickDestinoTag", destino));

        return new(alvo.Tipo == TipoDeRef.BranchLocal ? "refs/heads/" + destino : alvo.Ref, $"{destino} ({alvo.Descricao})");
    }

    async Task<DestinoResolvido> ResolverDestinoAtualAsync(string repo, CancellationToken cancelar)
    {
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length > 0) return new("HEAD", Mensagens.Formatar("BranchAtualSufixo", branch));

        var head = await consultas.HeadDestacadoAsync(repo, cancelar);
        return head is null ? new(null, "", Mensagens.Ler("CherryPickDestinoSemHead"))
            : new(head, Mensagens.Formatar("CherryPickDestinoDetached", head[..Math.Min(9, head.Length)]), HeadDestacado: head);
    }

    async Task<IReadOnlyList<CommitResumido>> CommitsNovosAsync(string repo, string termo, string referencia, CancellationToken cancelar)
    {
        var noDestino = PorNome(repo, termo).Argumento(referencia);
        var aplicados = (await PatchIdsAsync(repo, noDestino, cancelar)).Select(p => p.PatchId).ToHashSet();

        var foraDoDestino = PorNome(repo, termo).Opcao("--all").Opcao("--date-order").Opcao("--reverse").Opcao("--not").Argumento(referencia);
        var vistos = new HashSet<string>();
        var hashes = new List<string>();
        foreach (var (patchId, hash) in await PatchIdsAsync(repo, foraDoDestino, cancelar))
            if (!aplicados.Contains(patchId) && vistos.Add(patchId)) hashes.Add(hash);

        var commits = await historico.LerCommitsAsync(repo, hashes, cancelar: cancelar);
        var origens = await historico.OndeEstaoAsync(repo, hashes, cancelar: cancelar);
        return [.. commits.Select(c => c with { Origem = origens[c.Hash] })];
    }

    static GitArgs PorNome(string repo, string termo) =>
        Git.Em(repo).Comando("log").Opcao("--no-merges").Opcao("-i").Opcao("--fixed-strings").Opcao("--grep=" + termo).Opcao("-p").ComTimeout(ConsultasGit.TempoLongo);

    async Task<List<(string PatchId, string Hash)>> PatchIdsAsync(string repo, GitArgs log, CancellationToken cancelar)
    {
        var patchId = Git.Em(repo).Comando("patch-id").Opcao("--stable").ComTimeout(ConsultasGit.TempoLongo);
        var saida = await consultas.EncadearAsync(log, patchId, cancelar);
        var pares = new List<(string, string)>();
        foreach (var linha in saida.Linhas())
            if (linha.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 2 } p) pares.Add((p[0], p[1]));
        return pares;
    }
}
