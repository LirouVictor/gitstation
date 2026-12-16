namespace GitStation.Core.Worktrees;

public enum ModoDaWorktree { NovaBranch, BranchExistente, Revisao }

/// <param name="Repo">Pasta de onde a worktree nasce (o principal ou outra worktree do mesmo repositório).</param>
/// <param name="Branch">Nova branch, branch existente (local ou <c>origin/x</c>) ou commit/tag, conforme o modo.</param>
/// <param name="Base">Só na nova branch: de onde ela parte.</param>
public sealed record PedidoDeWorktree(string Repo, ModoDaWorktree Modo, string Branch, string Base, string Pasta)
{
    /// <summary>Caminhos relativos ignorados pelo git (<c>.env</c>, por exemplo) a copiar do principal para a pasta nova.</summary>
    public IReadOnlyList<string> Copiar { get; init; } = [];
}

/// <param name="Comando">O <c>git worktree add</c> que vai rodar, mostrado no rodapé do diálogo.</param>
/// <param name="BranchLocal">Branch que fica aberta na pasta nova; vazio no modo commit ou tag.</param>
public sealed record PlanoDeWorktree(PedidoDeWorktree Pedido, string Pasta, GitArgs Comando, string BranchLocal);

/// <param name="Avisos">Arquivos ignorados que não deu para copiar (a worktree foi criada).</param>
public sealed record WorktreeCriada(string Pasta, string BranchLocal, IReadOnlyList<string> Avisos);

/// <summary>
/// Nova worktree: valida a pasta (livre e fora de qualquer pasta do repositório) e a revisão, monta o <c>git worktree add</c>
/// e, depois de criar, copia os arquivos ignorados escolhidos. O plano é refeito na hora de criar: se a pasta foi ocupada ou a
/// branch passou a estar aberta em outra pasta, recusa.
/// </summary>
public sealed class CriacaoDeWorktree(IGit git, ConsultasGit consultas, GitAvancado avancado)
{
    public const string PadraoDaPasta = "{pai}\\{repo}.worktrees\\{branch}";

    public async Task<Resultado<PlanoDeWorktree>> PlanejarAsync(PedidoDeWorktree pedido, CancellationToken cancelar = default)
    {
        var branch = pedido.Branch.Trim();
        if (branch.Length == 0) return Falha(Mensagens.Ler(pedido.Modo == ModoDaWorktree.Revisao ? "WorktreeInformeRevisao" : "WorktreeInformeBranch"));
        var worktrees = await avancado.WorktreesAsync(pedido.Repo, cancelar);
        if (!worktrees.EhOk) return Resultado.Falha<PlanoDeWorktree>(worktrees.Erro);
        if (ValidarPasta(pedido.Pasta, worktrees.Valor) is { } erroDaPasta) return Resultado.Falha<PlanoDeWorktree>(erroDaPasta);
        var pasta = Path.GetFullPath(pedido.Pasta.Trim()).TrimEnd('\\', '/');
        var args = Git.Em(pedido.Repo).Comando("worktree").Argumento("add");

        switch (pedido.Modo)
        {
            case ModoDaWorktree.NovaBranch:
                if (!await consultas.NomeDeBranchValidoAsync(branch, cancelar) || branch.StartsWith('@') || branch.StartsWith('-'))
                    return Falha(Mensagens.Ler("WorktreeNomeInvalido"));
                if (await consultas.RefExisteAsync(pedido.Repo, "refs/heads/" + branch, cancelar))
                    return Falha(Mensagens.Formatar("WorktreeBranchJaExiste", branch));
                var baseDaBranch = pedido.Base.Trim().Length == 0 ? "HEAD" : pedido.Base.Trim();
                if (!await ResolveAsync(pedido.Repo, baseDaBranch, cancelar)) return Falha(Mensagens.Formatar("WorktreeRevisaoNaoExiste", baseDaBranch));
                return Ok(args.Opcao("-b", branch).Opcao("--").Argumento(pasta).Argumento(baseDaBranch), branch);

            case ModoDaWorktree.BranchExistente:
                var remota = await RemotaSemLocalAsync(pedido.Repo, branch, cancelar);
                if (remota is { } local)
                {
                    if (!await consultas.NomeDeBranchValidoAsync(local, cancelar)) return Falha(Mensagens.Ler("WorktreeNomeInvalido"));
                    return Ok(args.Opcao("--track").Opcao("-b", local).Opcao("--").Argumento(pasta).Argumento(branch), local);
                }
                if (!await consultas.RefExisteAsync(pedido.Repo, "refs/heads/" + branch, cancelar)) return Falha(Mensagens.Ler("WorktreeEscolhaBranch"));
                if (worktrees.Valor.FirstOrDefault(w => w.Branch == branch) is { } aberta)
                    return Falha(Mensagens.Formatar("WorktreeBranchAberta", branch, aberta.Principal ? Mensagens.Ler("WorktreePastaPrincipal") : aberta.Nome));
                return Ok(args.Opcao("--").Argumento(pasta).Argumento(branch), branch);

            default:
                if (!await ResolveAsync(pedido.Repo, branch, cancelar)) return Falha(Mensagens.Formatar("WorktreeRevisaoNaoExiste", branch));
                return Ok(args.Opcao("--detach").Opcao("--").Argumento(pasta).Argumento(branch), "");
        }

        Resultado<PlanoDeWorktree> Ok(GitArgs comando, string branchLocal) => Resultado.Ok(new PlanoDeWorktree(pedido, pasta, comando, branchLocal));
    }

    public async Task<Resultado<WorktreeCriada>> CriarAsync(PlanoDeWorktree plano, CancellationToken cancelar = default)
    {
        var atual = await PlanejarAsync(plano.Pedido, cancelar);
        if (!atual.EhOk) return Resultado.Falha<WorktreeCriada>(atual.Erro);
        if (atual.Valor.Comando.ToString() != plano.Comando.ToString())
            return Resultado.Falha<WorktreeCriada>(Mensagens.Ler("WorktreeMudouDesdeAPrevia"));
        var criada = await git.ExecutarAsync(atual.Valor.Comando.ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (!criada.EhOk) return Resultado.Falha<WorktreeCriada>(criada.Erro);
        var principal = DeteccaoDeWorktree.PrincipalDe(plano.Pedido.Repo) ?? plano.Pedido.Repo;
        var avisos = CopiaDeIgnorados.Copiar(principal, plano.Pasta, plano.Pedido.Copiar);
        return Resultado.Ok(new WorktreeCriada(plano.Pasta, plano.BranchLocal, avisos));
    }

    /// <summary>
    /// Arquivos e pastas que o git ignora no principal, para escolher o que copiar (pasta inteira vem com <c>/</c> no fim, como o
    /// git lista com <c>--directory</c>). Pastas de build e de pacotes ficam de fora: copiar <c>node_modules</c> não é o que se quer.
    /// </summary>
    public async Task<IReadOnlyList<string>> IgnoradosAsync(string principal, CancellationToken cancelar = default)
    {
        var args = Git.Em(principal).Comando("ls-files").Opcao("--others").Opcao("--ignored").Opcao("--exclude-standard").Opcao("--directory").Opcao("-z");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return [];
        string[] pesadas = ["bin/", "obj/", "node_modules/", "dist/", "build/", "target/", "out/", ".vs/", "packages/", ".gradle/", ".idea/"];
        return [.. saida.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(c => !pesadas.Any(p => c.Equals(p, StringComparison.OrdinalIgnoreCase) || c.EndsWith("/" + p, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.OrdinalIgnoreCase).Take(200)];
    }

    /// <summary>Pasta sugerida pelo padrão de Configurações > Git: <c>{pai}</c>, <c>{repo}</c> e <c>{branch}</c> (sem caracteres inválidos).</summary>
    public static string SugerirPasta(string padrao, string principal, string branch)
    {
        var repo = principal.TrimEnd('\\', '/');
        var modelo = string.IsNullOrWhiteSpace(padrao) ? PadraoDaPasta : padrao.Trim();
        var pai = Path.GetDirectoryName(repo) ?? repo;
        var texto = modelo.Replace("{pai}", pai, StringComparison.OrdinalIgnoreCase)
            .Replace("{repo}", Path.GetFileName(repo), StringComparison.OrdinalIgnoreCase)
            .Replace("{branch}", NomeDaPasta(branch), StringComparison.OrdinalIgnoreCase);
        return Path.IsPathFullyQualified(texto) ? texto : Path.Combine(pai, texto);
    }

    /// <summary>Nome de pasta a partir de uma branch: <c>origin/feature/pix</c> vira <c>feature-pix</c>.</summary>
    public static string NomeDaPasta(string branch)
    {
        var nome = branch.Trim();
        if (nome.StartsWith("origin/", StringComparison.Ordinal)) nome = nome[7..];
        var invalidos = Path.GetInvalidFileNameChars().Concat([' ', '/', '\\']).ToHashSet();
        var limpo = new string([.. nome.Select(c => invalidos.Contains(c) ? '-' : c)]);
        while (limpo.Contains("--", StringComparison.Ordinal)) limpo = limpo.Replace("--", "-", StringComparison.Ordinal);
        limpo = limpo.Trim('-', '.');
        return limpo.Length == 0 ? "worktree" : limpo;
    }

    /// <summary>Pasta absoluta, livre (inexistente ou vazia) e fora das pastas do repositório; nulo se está boa.</summary>
    public static Erro? ValidarPasta(string pasta, IReadOnlyList<WorktreeGit> worktrees)
    {
        if (string.IsNullOrWhiteSpace(pasta) || !Path.IsPathFullyQualified(pasta.Trim())) return new(Mensagens.Ler("WorktreeCaminhoAbsoluto"));
        string completa;
        try
        {
            completa = Path.GetFullPath(pasta.Trim()).TrimEnd('\\', '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new(Mensagens.Ler("WorktreeCaminhoAbsoluto"), ex.Message);
        }
        if (File.Exists(completa) || (Directory.Exists(completa) && Directory.EnumerateFileSystemEntries(completa).Any()))
            return new(Mensagens.Ler("WorktreePastaOcupada"), completa);
        if (worktrees.FirstOrDefault(w => Dentro(completa, w.Caminho)) is { } dentro)
            return new(Mensagens.Ler("WorktreePastaDentroDoRepositorio"), dentro.Caminho);
        return null;
    }

    static bool Dentro(string pasta, string raiz)
    {
        var r = Path.GetFullPath(raiz).TrimEnd('\\', '/');
        return pasta.Equals(r, StringComparison.OrdinalIgnoreCase) || pasta.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Nome da branch local a criar quando <paramref name="branch"/> é <c>origin/x</c> e não há <c>x</c> local; nulo nos outros casos.</summary>
    async Task<string?> RemotaSemLocalAsync(string repo, string branch, CancellationToken cancelar)
    {
        if (!branch.StartsWith("origin/", StringComparison.Ordinal) || branch.Length <= 7) return null;
        var local = branch[7..];
        return await consultas.RefExisteAsync(repo, "refs/remotes/" + branch, cancelar) && !await consultas.RefExisteAsync(repo, "refs/heads/" + local, cancelar)
            ? local : null;
    }

    async Task<bool> ResolveAsync(string repo, string revisao, CancellationToken cancelar) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options")
            .Argumento(revisao + "^{commit}"), cancelar)).Sucesso;

    static Resultado<PlanoDeWorktree> Falha(string causa) => Resultado.Falha<PlanoDeWorktree>(new Erro(causa));
}
