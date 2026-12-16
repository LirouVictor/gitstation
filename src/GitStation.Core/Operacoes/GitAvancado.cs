using System.Text;
using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes;

public sealed record WorktreeGit(string Caminho, string Branch, string Hash, bool Principal, bool Bloqueada)
{
    /// <summary>Texto do <c>lock --reason</c>; vazio sem motivo.</summary>
    public string MotivoDoBloqueio { get; init; } = "";

    /// <summary>O git marcou o registro como sem pasta (apagada fora do app): <c>git worktree prune</c> o tira.</summary>
    public bool Prunavel { get; init; }

    public string MotivoDePrunavel { get; init; } = "";

    public bool Detached { get; init; }

    public string Nome => Path.GetFileName(Caminho.TrimEnd('\\', '/'));
}

public enum PassoDoBisect { Iniciar, Bom, Ruim, Pular, Encerrar }
public enum AcaoDoRebaseInterativo { Pick, Edit, Squash, Fixup, Drop }
public sealed record PassoDoRebaseInterativo(AcaoDoRebaseInterativo Acao, string Hash);
public sealed record PlanoDoRebaseInterativo(string Base, string Head, string Branch, IReadOnlyList<CommitResumido> Commits);

public sealed partial class GitAvancado(IGit git, ConsultasGit consultas, ExploradorGit explorador)
{
    public async Task<IReadOnlyList<CommitResumido>> PrimeirosCommitsDoRebaseAsync(string repo, CancellationToken ct = default)
    {
        var args = Git.Em(repo).Comando("log").Opcao("--first-parent").Opcao("-100").Opcao("--format=%H%x1f%h%x1f%P%x1f%s")
            .Argumento("HEAD").Opcao("--");
        var log = await git.ExecutarAsync(args, ct);
        if (!log.EhOk) return [];
        // A interface usa o pai como base. O Core aceita apenas intervalos lineares.
        return [.. log.Valor.Linhas().Select(l => l.Split('\x1f', 4))
            .TakeWhile(p => p.Length == 4 && p[2].Length > 0 && !p[2].Contains(' '))
            .Select(p => new CommitResumido(p[0], p[1], "", "", p[3]))];
    }

    public async Task<Resultado<PlanoDoRebaseInterativo>> PlanejarRebaseAsync(string repo, string revisao, CancellationToken ct = default)
    {
        var branch = await consultas.BranchAtualAsync(repo, ct);
        if (branch.Length == 0) return Resultado.Falha<PlanoDoRebaseInterativo>(Mensagens.Ler("InterativoFacaCheckout"));
        var baseDoRebase = await explorador.ResolverAsync(repo, revisao);
        if (!baseDoRebase.EhOk) return Resultado.Falha<PlanoDoRebaseInterativo>(baseDoRebase.Erro);
        var head = await explorador.ResolverAsync(repo, "HEAD");
        if (!head.EhOk) return Resultado.Falha<PlanoDoRebaseInterativo>(head.Erro);
        if (!await consultas.EhAncestralAsync(repo, baseDoRebase.Valor, head.Valor, ct))
            return Resultado.Falha<PlanoDoRebaseInterativo>(Mensagens.Ler("InterativoAncestral"));
        var args = Git.Em(repo).Comando("log").Opcao("--reverse").Opcao("--topo-order").Opcao("--format=%H%x1f%h%x1f%P%x1f%s")
            .Argumento($"{baseDoRebase.Valor}..{head.Valor}");
        var log = await git.ExecutarAsync(args, ct);
        if (!log.EhOk) return Resultado.Falha<PlanoDoRebaseInterativo>(log.Erro);
        var linhas = log.Valor.Linhas().Select(l => l.Split('\x1f', 4)).Where(p => p.Length == 4).ToArray();
        if (linhas.Any(p => p[2].Contains(' ')))
            return Resultado.Falha<PlanoDoRebaseInterativo>(Mensagens.Ler("InterativoMerges"));
        if (linhas.Length == 0) return Resultado.Falha<PlanoDoRebaseInterativo>(Mensagens.Ler("InterativoNenhum"));
        return Resultado.Ok(new PlanoDoRebaseInterativo(baseDoRebase.Valor, head.Valor, branch,
            linhas.Select(p => new CommitResumido(p[0], p[1], "", "", p[3])).ToArray()));
    }

    public static Resultado<IReadOnlyList<PassoDoRebaseInterativo>> InterpretarPlano(string texto, PlanoDoRebaseInterativo plano)
    {
        var esperados = plano.Commits.Select(c => c.Hash).ToHashSet(StringComparer.Ordinal);
        var passos = new List<PassoDoRebaseInterativo>();
        foreach (var linha in texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (linha.StartsWith('#')) continue;
            var partes = linha.Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || !Enum.TryParse<AcaoDoRebaseInterativo>(partes[0], true, out var acao)
                || !acao.ToString().Equals(partes[0], StringComparison.OrdinalIgnoreCase) || !esperados.Remove(partes[1]))
                return Resultado.Falha<IReadOnlyList<PassoDoRebaseInterativo>>(Mensagens.Formatar("InterativoLinhaInvalida", linha));
            passos.Add(new(acao, partes[1]));
        }

        if (esperados.Count > 0) return Resultado.Falha<IReadOnlyList<PassoDoRebaseInterativo>>(Mensagens.Ler("InterativoIncluaTodos"));
        var primeiro = passos.FirstOrDefault(p => p.Acao != AcaoDoRebaseInterativo.Drop);
        if (primeiro?.Acao is AcaoDoRebaseInterativo.Squash or AcaoDoRebaseInterativo.Fixup)
            return Resultado.Falha<IReadOnlyList<PassoDoRebaseInterativo>>(Mensagens.Ler("InterativoSquash"));
        return Resultado.Ok<IReadOnlyList<PassoDoRebaseInterativo>>(passos);
    }

    public Task<Resultado<SaidaProcesso>> RebaseInterativoAsync(string repo, PlanoDoRebaseInterativo plano, string texto, CancellationToken ct)
        => RebaseInterativoAsync(repo, plano, texto, mensagemCombinada: null, ct);

    async Task<Resultado<SaidaProcesso>> RebaseInterativoAsync(string repo, PlanoDoRebaseInterativo plano, string texto,
        string? mensagemCombinada, CancellationToken ct)
    {
        var passos = InterpretarPlano(texto, plano);
        if (!passos.EhOk) return Resultado.Falha<SaidaProcesso>(passos.Erro);
        var atual = await PlanejarRebaseAsync(repo, plano.Base, ct);
        if (!atual.EhOk) return Resultado.Falha<SaidaProcesso>(atual.Erro);
        if (atual.Valor.Head != plano.Head || atual.Valor.Branch != plano.Branch)
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("InterativoMudou"));
        if (await BisectAtivoAsync(repo, ct) || await consultas.OperacaoEmAndamentoAsync(repo, ct) is { Length: > 0 })
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("InterativoConclua"));

        var arquivo = Path.Combine(Path.GetTempPath(), $"gitstation-rebase-{Guid.NewGuid():N}.txt");
        var mensagem = mensagemCombinada is null ? null : arquivo + ".msg";
        try
        {
            await File.WriteAllLinesAsync(arquivo, passos.Valor.Select(p => $"{p.Acao.ToString().ToLowerInvariant()} {p.Hash}"),
                new UTF8Encoding(false), ct);
            var args = Git.Em(repo).ComEditorDeSequencia(EditorDoArquivo(arquivo)).Config("rebase.updateRefs", "false");
            if (mensagem is not null)
            {
                await File.WriteAllTextAsync(mensagem, mensagemCombinada + "\n", new UTF8Encoding(false), ct);
                args = args.ComEditorDeCommit(EditorDoArquivo(mensagem)).Config("commit.cleanup", "verbatim");
            }
            args = args
                .Comando("rebase").Opcao("--interactive").Opcao("--no-autostash").Opcao("--no-autosquash")
                .Opcao("--no-rebase-merges").Opcao("--no-fork-point");
            if (mensagem is not null)
                args = args.Opcao("--reapply-cherry-picks").Opcao("--keep-empty").Opcao("--empty=keep");
            return await git.ExecutarAsync(args.Argumento(plano.Base).ComTimeout(ConsultasGit.TempoLongo), ct);
        }
        finally
        {
            try { File.Delete(arquivo); } catch (IOException) { }
            if (mensagem is not null)
                try { File.Delete(mensagem); } catch (IOException) { }
        }
    }

    internal static string EditorDoArquivo(string arquivo) =>
        "sh -c 'cat -- \"$0\" > \"$1\"' '" + arquivo.Replace('\\', '/').Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";

    public async Task<bool> BisectAtivoAsync(string repo, CancellationToken ct = default)
    {
        var caminho = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento("BISECT_START"), ct);
        return caminho.Sucesso && File.Exists(Path.GetFullPath(caminho.Texto.TrimEnd('\r', '\n'), repo));
    }

    public async Task<Resultado<SaidaProcesso>> BisectAsync(string repo, PassoDoBisect passo, string bom, string ruim, CancellationToken ct,
        string? revisaoEsperada = null)
    {
        var ativo = await BisectAtivoAsync(repo, ct);
        var args = Git.Em(repo).Comando("bisect");
        if (passo == PassoDoBisect.Iniciar)
        {
            if (ativo || await consultas.OperacaoEmAndamentoAsync(repo, ct) is { Length: > 0 })
                return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("BisectConclua"));
            var baseBoa = await explorador.ResolverAsync(repo, bom);
            if (!baseBoa.EhOk) return Resultado.Falha<SaidaProcesso>(baseBoa.Erro);
            var baseRuim = await explorador.ResolverAsync(repo, ruim);
            if (!baseRuim.EhOk) return Resultado.Falha<SaidaProcesso>(baseRuim.Erro);
            if (baseBoa.Valor == baseRuim.Valor)
                return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("BisectRevisoesIguais"));
            var status = await git.ExecutarAsync(Git.Em(repo).Comando("status").Opcao("--porcelain"), ct);
            if (!status.EhOk || status.Valor.Texto.Length != 0)
                return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("BisectPastaLimpa"));
            args = args.Argumento("start").Argumento(baseRuim.Valor).Argumento(baseBoa.Valor).Opcao("--");
        }
        else
        {
            if (!ativo) return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("BisectNenhum"));
            if (revisaoEsperada is not null && passo != PassoDoBisect.Encerrar)
            {
                var revisao = await explorador.ResolverAsync(repo, "HEAD");
                if (!revisao.EhOk) return Resultado.Falha<SaidaProcesso>(revisao.Erro);
                if (revisao.Valor != revisaoEsperada)
                    return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("BisectRevisaoMudou"));
            }
            args = args.Argumento(passo switch
            {
                PassoDoBisect.Bom => "good",
                PassoDoBisect.Ruim => "bad",
                PassoDoBisect.Pular => "skip",
                PassoDoBisect.Encerrar => "reset",
                _ => throw new ArgumentOutOfRangeException(nameof(passo)),
            });
        }
        return await git.ExecutarAsync(args.ComTimeout(ConsultasGit.TempoLongo), ct);
    }

    public async Task<Resultado<IReadOnlyList<WorktreeGit>>> WorktreesAsync(string repo, CancellationToken ct = default)
    {
        var resultado = await git.ExecutarAsync(Git.Em(repo).Comando("worktree").Argumento("list").Opcao("--porcelain").Opcao("-z"), ct);
        return resultado.Mapear(s => InterpretarWorktrees(s.Texto));
    }

    /// <summary>
    /// Saída de <c>git worktree list --porcelain -z</c>: campos separados por NUL e entradas por um campo vazio. Com <c>-z</c>, o motivo
    /// de <c>locked</c> e <c>prunable</c> vem sem aspas nem escape.
    /// </summary>
    public static IReadOnlyList<WorktreeGit> InterpretarWorktrees(string texto) =>
    [
        .. texto.Split("\0\0", StringSplitOptions.RemoveEmptyEntries).Select((bloco, i) =>
        {
            var partes = bloco.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            string? Campo(string nome) => partes.FirstOrDefault(p => p == nome || p.StartsWith(nome + " ", StringComparison.Ordinal)) is { } p
                ? (p.Length > nome.Length ? p[(nome.Length + 1)..] : "") : null;
            var branch = Campo("branch") ?? "";
            // O git devolve "C:/x/y" no Windows; com a barra do sistema a pasta aparece como o usuário a conhece.
            return new WorktreeGit((Campo("worktree") ?? "").Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar),
                branch.StartsWith("refs/heads/", StringComparison.Ordinal) ? branch["refs/heads/".Length..] : branch,
                Campo("HEAD") ?? "", i == 0, Campo("locked") is not null)
            {
                MotivoDoBloqueio = Campo("locked") ?? "",
                Prunavel = Campo("prunable") is not null,
                MotivoDePrunavel = Campo("prunable") ?? "",
                Detached = Campo("detached") is not null,
            };
        }).Where(w => w.Caminho.Length > 0),
    ];

    public async Task<Resultado<SaidaProcesso>> AdicionarWorktreeAsync(string repo, string caminho, string revisao, string novaBranch, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(caminho)) return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeCaminhoAbsoluto"));
        var args = Git.Em(repo).Comando("worktree").Argumento("add");
        if (novaBranch.Length > 0)
        {
            if (!await consultas.NomeDeBranchValidoAsync(novaBranch, ct) || novaBranch.StartsWith('@'))
                return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeNomeInvalido"));
            var baseDoTrabalho = await explorador.ResolverAsync(repo, revisao);
            if (!baseDoTrabalho.EhOk) return Resultado.Falha<SaidaProcesso>(baseDoTrabalho.Erro);
            return await git.ExecutarAsync(args.Opcao("-b", novaBranch).Opcao("--").Argumento(caminho).Argumento(baseDoTrabalho.Valor), ct);
        }
        var branch = "refs/heads/" + revisao;
        if (!await consultas.RefExisteAsync(repo, branch, ct))
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeEscolhaBranch"));
        return await git.ExecutarAsync(args.Opcao("--").Argumento(caminho).Argumento(revisao), ct);
    }

    public Task<Resultado<SaidaProcesso>> RemoverWorktreeAsync(string repo, string caminho, CancellationToken ct) =>
        RemoverWorktreeAsync(repo, caminho, null, ct);

    public Task<Resultado<SaidaProcesso>> RemoverWorktreeAsync(string repo, WorktreeGit selecionada, CancellationToken ct) =>
        RemoverWorktreeAsync(repo, selecionada.Caminho, selecionada, ct);

    async Task<Resultado<SaidaProcesso>> RemoverWorktreeAsync(string repo, string caminho, WorktreeGit? selecionada, CancellationToken ct)
    {
        var worktrees = await WorktreesAsync(repo, ct);
        if (!worktrees.EhOk) return Resultado.Falha<SaidaProcesso>(worktrees.Erro);
        var alvo = worktrees.Valor.FirstOrDefault(w => !w.Principal && !w.Bloqueada
            && MesmaPasta(w.Caminho, caminho));
        if (alvo is null) return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeEscolhaDesbloqueada"));
        if (selecionada is not null && (alvo.Hash != selecionada.Hash || alvo.Branch != selecionada.Branch))
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeRevisaoMudou"));
        var status = await git.ExecutarAsync(Git.Em(alvo.Caminho).Comando("status").Opcao("--porcelain").Opcao("--untracked-files=all").Opcao("--ignored=matching"), ct);
        if (!status.EhOk) return Resultado.Falha<SaidaProcesso>(status.Erro);
        if (status.Valor.Texto.Length != 0)
            return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeTemAlteracoes"));
        return await git.ExecutarAsync(Git.Em(repo).Comando("worktree").Argumento("remove").Opcao("--").Argumento(alvo.Caminho), ct);
    }

    public Task<Resultado<SaidaProcesso>> BloquearWorktreeAsync(string repo, string caminho, bool bloquear, CancellationToken ct) =>
        BloquearWorktreeAsync(repo, caminho, bloquear, "", ct);

    public async Task<Resultado<SaidaProcesso>> BloquearWorktreeAsync(string repo, string caminho, bool bloquear, string motivo, CancellationToken ct)
    {
        var worktrees = await WorktreesAsync(repo, ct);
        if (!worktrees.EhOk) return Resultado.Falha<SaidaProcesso>(worktrees.Erro);
        var alvo = worktrees.Valor.FirstOrDefault(w => !w.Principal && MesmaPasta(w.Caminho, caminho));
        if (alvo is null) return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeEscolha"));
        if (alvo.Bloqueada == bloquear) return Resultado.Falha<SaidaProcesso>(Mensagens.Ler("WorktreeJaNoEstado"));
        var args = Git.Em(repo).Comando("worktree").Argumento(bloquear ? "lock" : "unlock");
        if (bloquear && motivo.Trim().Length > 0) args = args.Opcao("--reason", motivo.Trim());
        return await git.ExecutarAsync(args.Opcao("--").Argumento(alvo.Caminho), ct);
    }
}

public sealed partial class GitAvancado
{
    public static bool MesmaPasta(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}

public sealed class OperacaoGitAvancada(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso,
    Projeto destino, string id, string nome, bool destrutiva, Func<CancellationToken, Task<Resultado<SaidaProcesso>>> executar)
    : OperacaoEmLote<Nada, Nada>(projetos, dialogos, progresso)
{
    public override string Id => id;
    public override string Nome => nome;
    public override bool Destrutiva => destrutiva;
    public override IReadOnlyList<Projeto> ProjetosAlvo(Nada opcoes) => [destino];

    protected override async Task<ResultadoDoProjeto<Nada>> ExecutarEmProjeto(Projeto projeto, Nada opcoes, CancellationToken cancelar)
    {
        var resultado = await executar(cancelar);
        if (!resultado.EhOk) return ResultadoDoProjeto<Nada>.Falha(resultado.Erro);
        var texto = string.Join(Environment.NewLine, new[] { resultado.Valor.Texto.Trim(), resultado.Valor.TextoErro.Trim() }.Where(t => t.Length > 0));
        return ResultadoDoProjeto<Nada>.Ok(default, texto.Length == 0 ? Mensagens.Ler("Concluido") : texto);
    }
}
