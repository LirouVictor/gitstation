using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Operacoes.Excluir;

public enum TipoDeRefAlvo { Nenhum, Branch, Tag }

/// <summary>Um nome em um projeto: o que é (branch ou tag), onde existe e o que será excluído.</summary>
public sealed record AlvoDeExclusao(string Nome)
{
    public TipoDeRefAlvo Tipo { get; init; }

    public bool ExcluirLocal { get; init; }

    public bool ExcluirRemoto { get; init; }

    public string ShaLocal { get; init; } = "";

    public string ShaRemoto { get; init; } = "";

    internal string? UrlRemota { get; init; }

    internal string Ref => (Tipo == TipoDeRefAlvo.Tag ? "refs/tags/" : "refs/heads/") + Nome;

    /// <summary>Já está mesclada em outra branch (limpeza): o conteúdo continua existindo, sem backup.</summary>
    public bool DispensaBackup { get; init; }

    public string Aviso { get; init; } = "";

    public string Erro { get; init; } = "";

    public bool Nada => !ExcluirLocal && !ExcluirRemoto;

    public string Rotulo => (Tipo == TipoDeRefAlvo.Tag ? "tag " : "branch ") + Nome;
}

/// <summary>Branches e tags do origin (consulta ao vivo com <c>ls-remote</c>); <see cref="Erro"/> preenchido se não foi possível consultar.</summary>
public sealed record RefsDoOrigin(IReadOnlyDictionary<string, string> Branches, IReadOnlyDictionary<string, string> Tags, string Erro = "")
{
    internal string? UrlDePush { get; init; }
}

/// <param name="Backup">Antes de apagar, copia o conteúdo para uma branch nova; se o backup falhar nada é apagado.</param>
/// <param name="Prefixo">Prefixo da branch de backup (ex.: <c>backup/</c>).</param>
public sealed record OpcoesDeBackup(bool Backup, string Prefixo, DateTime Data);

public sealed record ResultadoDaExclusao(IReadOnlyList<string> Feito, IReadOnlyList<string> Backups, bool Falhou, string Detalhe = "");

/// <summary>Avalia e exclui branches e tags (local e/ou origin) com backup. Usado por Excluir e pela Limpeza.</summary>
public sealed class ExclusorDeRefs(IGit git, ConsultasGit consultas, IRegrasDeProtecao regras)
{
    public async Task<RefsDoOrigin> LerOriginAsync(string repo, CancellationToken cancelar)
    {
        var url = await DestinoRemoto.LerUrlDePushAsync(git, repo, "origin", cancelar);
        if (!url.EhOk) return new(new Dictionary<string, string>(), new Dictionary<string, string>(), url.Erro.Causa);
        var refs = await DestinoRemoto.LerRefsAsync(git, repo, "origin", url.Valor, referencia: null, cancelar);
        if (!refs.EhOk) return new(new Dictionary<string, string>(), new Dictionary<string, string>(), refs.Erro.Causa);

        var branches = new Dictionary<string, string>(StringComparer.Ordinal);
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (referencia, sha) in refs.Valor)
        {
            if (referencia.StartsWith("refs/heads/", StringComparison.Ordinal)) branches[referencia[11..]] = sha;
            else if (referencia.StartsWith("refs/tags/", StringComparison.Ordinal)) tags[referencia[10..]] = sha;
        }

        return new(branches, tags) { UrlDePush = url.Valor };
    }

    /// <summary>Se o nome não existe como branch nos modos escolhidos, procura uma tag (branch tem prioridade).</summary>
    public async Task<AlvoDeExclusao> AvaliarAsync(string repo, string nome, bool local, bool remoto, RefsDoOrigin? origin, string atual, CancellationToken cancelar)
    {
        var alvo = new AlvoDeExclusao(nome);
        var comOrigin = remoto && origin is not null;
        if (remoto && origin?.Erro.Length > 0 && !local) return alvo with { Erro = origin.Erro };

        bool bl = await consultas.RefExisteAsync(repo, "refs/heads/" + nome, cancelar), tl = await consultas.RefExisteAsync(repo, "refs/tags/" + nome, cancelar);
        bool br = comOrigin && origin!.Branches.ContainsKey(nome), tr = comOrigin && origin!.Tags.ContainsKey(nome);
        var tipo = (local && bl) || br ? TipoDeRefAlvo.Branch : (local && tl) || tr ? TipoDeRefAlvo.Tag : TipoDeRefAlvo.Nenhum;
        if (tipo == TipoDeRefAlvo.Nenhum) return alvo with { Aviso = await NaoEncontradoAsync(repo, nome, local, remoto, bl || tl, origin, cancelar) };

        var ehBranch = tipo == TipoDeRefAlvo.Branch;
        var (existeLocal, existeRemoto) = ehBranch ? (bl, br) : (tl, tr);
        alvo = alvo with { Tipo = tipo, ExcluirLocal = local && existeLocal, ExcluirRemoto = remoto && existeRemoto };
        alvo = alvo with
        {
            ShaLocal = existeLocal ? await LerShaLocalAsync(repo, alvo.Ref, cancelar) : "",
            ShaRemoto = existeRemoto ? (ehBranch ? origin!.Branches[nome] : origin!.Tags[nome]) : "",
            UrlRemota = existeRemoto ? origin?.UrlDePush : null,
        };
        return Restringir(alvo, ehBranch, atual, origin);
    }

    /// <summary>Apaga o alvo. Com backup, o conteúdo vai antes para uma branch nova; se o backup falhar nada é apagado.</summary>
    public async Task<ResultadoDaExclusao> ExcluirAsync(string repo, AlvoDeExclusao alvo, OpcoesDeBackup backup, CancellationToken cancelar)
    {
        var backups = new List<string>();
        if (await MudouAsync(repo, alvo, conferirRemoto: true, cancelar) is { } mudanca) return new([], backups, true, mudanca);
        if (backup.Backup && !alvo.DispensaBackup)
        {
            var erro = await FazerBackupAsync(repo, alvo, backup, backups, cancelar);
            if (erro is not null) return new([], backups, true, erro);
        }

        var feito = new List<string>();
        var falhou = false;
        var detalhe = "";
        if (alvo.ExcluirRemoto)
        {
            if (!await IrParaMesmoDestinoAsync(repo, alvo, cancelar)) return new([], backups, true, "O endereço de push do origin mudou depois da prévia.");
            var destino = await DestinoRemoto.ComandoPushAsync(git, repo, "origin", alvo.UrlRemota!, cancelar);
            if (!destino.EhOk) return new([], backups, true, destino.Erro.Causa);
            var args = destino.Valor.Args.Opcao($"--force-with-lease={alvo.Ref}:{alvo.ShaRemoto}")
                .Caminhos([destino.Valor.Nome, ":" + alvo.Ref]);
            var push = await git.ExecutarBrutoAsync(args, cancelar);
            if (!push.Sucesso) return new([], backups, true, $"o origin recusou a exclusão de {alvo.Rotulo}. A referência pode ter mudado depois da prévia.");
            feito.Add("remoto");
        }

        if (alvo.ExcluirLocal)
        {
            var erro = await ExcluirLocalAsync(repo, alvo, cancelar);
            if (erro is null) feito.Add("local");
            else (falhou, detalhe) = (true, erro);
        }

        return new(feito, backups, falhou, detalhe);
    }

    async Task<string?> MudouAsync(string repo, AlvoDeExclusao alvo, bool conferirRemoto, CancellationToken cancelar)
    {
        if (alvo.Tipo == TipoDeRefAlvo.Branch && regras.ProtegidaParaExclusao(alvo.Nome)) return "A proteção de branches bloqueou a exclusão.";
        if (alvo.ExcluirLocal && (alvo.ShaLocal.Length == 0 || await LerShaLocalAsync(repo, alvo.Ref, cancelar) != alvo.ShaLocal))
            return "A referência local mudou depois da prévia. Abra a operação novamente.";
        if (alvo.ExcluirLocal && alvo.Tipo == TipoDeRefAlvo.Branch && await EmUsoAsync(repo, alvo.Ref, cancelar))
            return "A branch está em uso em uma pasta de trabalho.";
        if (!conferirRemoto || !alvo.ExcluirRemoto) return null;
        if (!await IrParaMesmoDestinoAsync(repo, alvo, cancelar)) return "O endereço de push do origin mudou depois da prévia.";
        var refs = await DestinoRemoto.LerRefsAsync(git, repo, "origin", alvo.UrlRemota!, alvo.Ref, cancelar);
        if (!refs.EhOk) return refs.Erro.Causa;
        return alvo.ShaRemoto.Length > 0 && refs.Valor.GetValueOrDefault(alvo.Ref) == alvo.ShaRemoto
            ? null : "A referência remota mudou depois da prévia. Abra a operação novamente.";
    }

    async Task<string?> ExcluirLocalAsync(string repo, AlvoDeExclusao alvo, CancellationToken cancelar)
    {
        if (await MudouAsync(repo, alvo, conferirRemoto: false, cancelar) is { } mudanca) return mudanca;
        var args = Git.Em(repo).Comando("update-ref").Opcao("--no-deref").Opcao("-d").Caminhos([alvo.Ref, alvo.ShaLocal]);
        if (!(await git.ExecutarBrutoAsync(args, cancelar)).Sucesso) return "O Git recusou a exclusão local. A referência pode ter mudado depois da prévia.";
        if (alvo.Tipo == TipoDeRefAlvo.Branch)
            await git.ExecutarBrutoAsync(Git.Em(repo).Comando("config").Opcao("--local").Opcao("--remove-section").Caminhos(["branch." + alvo.Nome]), cancelar);
        return null;
    }

    async Task<bool> EmUsoAsync(string repo, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("worktree").Argumento("list").Opcao("--porcelain").Opcao("-z");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return true;
        string? pasta = null;
        foreach (var campo in saida.Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (campo == "branch " + referencia) return true;
            if (campo.StartsWith("worktree ", StringComparison.Ordinal)) pasta = campo[9..];
            if (campo == "detached" && pasta is not null && Directory.Exists(pasta) && await OperacaoUsaBranchAsync(pasta, referencia, cancelar)) return true;
        }
        return false;
    }

    // No rebase e no bisect, a branch em uso pode não ser o HEAD do worktree.
    async Task<bool> OperacaoUsaBranchAsync(string pasta, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(pasta).Comando("rev-parse").Opcao("--path-format=absolute")
            .Opcao("--git-path", "rebase-merge/head-name").Opcao("--git-path", "rebase-apply/head-name").Opcao("--git-path", "BISECT_START");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso) return true;
        foreach (var caminho in saida.Linhas())
        {
            if (!File.Exists(caminho)) continue;
            var branch = (await File.ReadAllTextAsync(caminho, cancelar)).Trim();
            if (branch == referencia || branch == referencia[11..]) return true;
        }
        return false;
    }

    async Task<bool> IrParaMesmoDestinoAsync(string repo, AlvoDeExclusao alvo, CancellationToken cancelar)
    {
        var url = await DestinoRemoto.LerUrlDePushAsync(git, repo, "origin", cancelar);
        return url.EhOk && url.Valor == alvo.UrlRemota;
    }

    async Task<string> LerShaLocalAsync(string repo, string referencia, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options").Argumento(referencia);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        return saida.Sucesso ? saida.PrimeiraLinha().Trim() : "";
    }

    async Task<string?> FazerBackupAsync(string repo, AlvoDeExclusao alvo, OpcoesDeBackup opcoes, List<string> criados, CancellationToken cancelar)
    {
        var ehTag = alvo.Tipo == TipoDeRefAlvo.Tag;
        var nomeBase = opcoes.Prefixo.Trim() + (ehTag ? "tag-" : "") + alvo.Nome.Replace('/', '-') + "-" + opcoes.Data.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string shaLocal = alvo.ExcluirLocal ? alvo.ShaLocal : "", shaRemoto = alvo.ExcluirRemoto ? alvo.ShaRemoto : "";
        if (shaRemoto.Length > 0 && !(await git.ExecutarBrutoAsync(Git.Em(repo).Comando("cat-file").Opcao("-e").Argumento(shaRemoto + "^{commit}"), cancelar)).Sucesso)
            await DestinoRemoto.BuscarRefAsync(git, repo, "origin", alvo.UrlRemota!, alvo.Ref, cancelar);

        var copias = new List<(string Nome, string Sha)>();
        if (shaLocal.Length > 0) copias.Add((nomeBase, shaLocal));
        if (shaRemoto.Length > 0 && shaRemoto != shaLocal) copias.Add((shaLocal.Length > 0 ? nomeBase + "-origin" : nomeBase, shaRemoto));
        if (copias.Count == 0) return "não foi possível criar/enviar o backup; nada foi excluído";

        foreach (var (nome, sha) in copias)
        {
            if (!await consultas.NomeDeBranchValidoAsync(nome, cancelar)) return $"nome de backup inválido ({nome}); nada foi excluído";
            if (!(await git.ExecutarBrutoAsync(Git.Em(repo).Comando("branch").Argumento(nome).Argumento(sha), cancelar)).Sucesso)
                return "não foi possível criar o backup; nada foi excluído";
            criados.Add(nome);
        }

        return alvo.ExcluirRemoto ? await EnviarBackupsAsync(repo, alvo, criados, cancelar) : null;
    }

    async Task<string?> EnviarBackupsAsync(string repo, AlvoDeExclusao alvo, List<string> backups, CancellationToken cancelar)
    {
        if (!await IrParaMesmoDestinoAsync(repo, alvo, cancelar)) return "O endereço de push do origin mudou depois da prévia.";
        var destino = await DestinoRemoto.ComandoPushAsync(git, repo, "origin", alvo.UrlRemota!, cancelar);
        if (!destino.EhOk) return destino.Erro.Causa;
        foreach (var nome in backups)
        {
            var args = destino.Valor.Args.Opcao($"--force-with-lease=refs/heads/{nome}:")
                .Caminhos([destino.Valor.Nome, $"refs/heads/{nome}:refs/heads/{nome}"]);
            var push = await git.ExecutarBrutoAsync(args, cancelar);
            if (!push.Sucesso) return "não foi possível enviar o backup ao origin; nada foi excluído";
        }

        return null;
    }

    AlvoDeExclusao Restringir(AlvoDeExclusao alvo, bool ehBranch, string atual, RefsDoOrigin? origin)
    {
        if (ehBranch && regras.ProtegidaParaExclusao(alvo.Nome) && !alvo.Nada)
            alvo = alvo with { ExcluirLocal = false, ExcluirRemoto = false, Aviso = "BLOQUEADA: branch protegida (Configurações > Proteção de branches)" };
        if (ehBranch && alvo.ExcluirLocal && atual == alvo.Nome)
            alvo = alvo with { ExcluirLocal = false, Aviso = "é a branch atual: faça checkout em outra para excluir localmente" };
        if (origin?.Erro.Length > 0 && alvo.ExcluirRemoto is false)
            alvo = alvo with { Aviso = alvo.Aviso + (alvo.Aviso.Length > 0 ? "; " : "") + origin.Erro };
        return alvo.Nada && alvo.Aviso.Length == 0 ? alvo with { Aviso = "nada para excluir nos modos escolhidos" } : alvo;
    }

    async Task<string> NaoEncontradoAsync(string repo, string nome, bool local, bool remoto, bool existeLocal, RefsDoOrigin? origin, CancellationToken cancelar)
    {
        const string baseTexto = "não encontrado como branch nem como tag";
        if (remoto && !local && existeLocal) return baseTexto + " no origin (existe só neste computador: marque Local)";
        if (local && !remoto && await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + nome, cancelar)) return baseTexto + " neste computador (existe no origin: marque Remoto)";
        return remoto && origin?.Erro.Length > 0 ? $"{baseTexto} ({origin.Erro})" : baseTexto;
    }

}
