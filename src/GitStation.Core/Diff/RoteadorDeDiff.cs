using GitStation.Core.Configuracoes;

namespace GitStation.Core.Diff;

/// <summary>O que comparar: alterações locais (sem revisões) ou revisões; um arquivo só ou o repositório inteiro.</summary>
public sealed record AlvoDoDiff(string Repo, string? Arquivo = null, RevisoesDoDiff? Revisoes = null);

/// <summary>Como abrir o diff escolhido nas configurações.</summary>
public abstract record AberturaDoDiff
{
    /// <summary>A janela de diff do GitStation.</summary>
    public sealed record Interno : AberturaDoDiff;

    /// <summary>Um programa com a linha de comando pronta (TortoiseGitProc).</summary>
    public sealed record Programa(string Exe, string Argumentos) : AberturaDoDiff;

    /// <summary><c>git difftool</c>, que só termina quando a ferramenta fecha.</summary>
    public sealed record DiffToolDoGit(GitArgs Comando) : AberturaDoDiff;
}

/// <summary>
/// Decide entre o diff interno e a ferramenta externa configurada. O externo não cobre tudo: arquivo novo fora do git e
/// commit raiz não têm "antes" para a ferramenta, então ficam no interno.
/// </summary>
public sealed class RoteadorDeDiff(IGit git)
{
    const string NomeDaFerramenta = "gitstation-winmerge";

    public async Task<Resultado<AberturaDoDiff>> DecidirAsync(AlvoDoDiff alvo, string ferramenta, string? exeTortoise, string? exeWinMerge,
        ConfigDeCaminhos? caminhos = null, CancellationToken cancelar = default)
    {
        ferramenta = FerramentasDeDiff.Normalizar(ferramenta);
        if (ferramenta == FerramentasDeDiff.Interno) return Ok(new AberturaDoDiff.Interno());
        if (ferramenta == FerramentasDeDiff.Tortoise && exeTortoise is null)
            return Resultado.Falha<AberturaDoDiff>(new Erro(Mensagens.Ler("TortoiseNaoEncontrado"),
                Mensagens.Ler("TortoiseInstale")));
        if (ferramenta == FerramentasDeDiff.WinMerge && exeWinMerge is null)
            return Resultado.Falha<AberturaDoDiff>(new Erro(Mensagens.Ler("WinMergeNaoEncontrado"),
                Mensagens.Ler("WinMergeInstale")));

        if (ferramenta == FerramentasDeDiff.Personalizada && FerramentaPersonalizada.Validar(caminhos ?? new()) is { } erro)
            return Resultado.Falha<AberturaDoDiff>(erro);
        var par = await RevisoesAsync(alvo, cancelar);
        if (!par.EhOk) return Resultado.Falha<AberturaDoDiff>(par.Erro);
        if (par.Valor is null) return Ok(new AberturaDoDiff.Interno());
        var (antes, depois) = par.Valor.Value;
        if (ferramenta == FerramentasDeDiff.Personalizada)
            return Ok(new AberturaDoDiff.DiffToolDoGit(FerramentaPersonalizada.Comparar(caminhos!, alvo, antes, depois)));
        return Ok(ferramenta == FerramentasDeDiff.Tortoise
            ? new AberturaDoDiff.Programa(exeTortoise!, ArgumentosDoTortoise(alvo, antes, depois))
            : new AberturaDoDiff.DiffToolDoGit(ComandoDoWinMerge(alvo, exeWinMerge!, antes, depois)));
    }

    static Resultado<AberturaDoDiff> Ok(AberturaDoDiff abertura) => Resultado.Ok(abertura);

    /// <summary>
    /// Resolver conflitos na ferramenta escolhida. TortoiseGit: a janela "Resolve" dele, que lista os arquivos em conflito
    /// (abrir não marca nada como resolvido). WinMerge: <c>git mergetool</c> com três vias, arquivo por arquivo.
    /// </summary>
    public static Resultado<AberturaDoDiff> DecidirConflito(string repo, string ferramenta, string? exeTortoise, string? exeWinMerge, ConfigDeCaminhos? caminhos = null)
    {
        ferramenta = FerramentasDeDiff.Normalizar(ferramenta);
        if (ferramenta == FerramentasDeDiff.Interno) return Ok(new AberturaDoDiff.Interno());
        if (ferramenta == FerramentasDeDiff.Tortoise)
            return exeTortoise is null ? Resultado.Falha<AberturaDoDiff>(new Erro(Mensagens.Ler("TortoiseNaoEncontrado"),
                    Mensagens.Ler("TortoiseInstale")))
                : Ok(new AberturaDoDiff.Programa(exeTortoise, $"/command:resolve /path:\"{repo.TrimEnd('\\', '/')}\""));
        if (ferramenta == FerramentasDeDiff.Personalizada)
        {
            if (caminhos is null || string.IsNullOrWhiteSpace(caminhos.ArgumentosConflito)) return Ok(new AberturaDoDiff.Interno());
            if (FerramentaPersonalizada.Validar(caminhos) is { } erro) return Resultado.Falha<AberturaDoDiff>(erro);
            return Ok(new AberturaDoDiff.DiffToolDoGit(FerramentaPersonalizada.Resolver(caminhos, repo)));
        }
        if (exeWinMerge is null)
            return Resultado.Falha<AberturaDoDiff>(new Erro(Mensagens.Ler("WinMergeNaoEncontrado"),
                Mensagens.Ler("WinMergeInstale")));
        return Ok(new AberturaDoDiff.DiffToolDoGit(ComandoDeConflitoDoWinMerge(repo, exeWinMerge)));
    }

    /// <summary>
    /// Seu lado à esquerda, base no meio, o que entra à direita; o resultado sai pelo <c>-o</c>. Sem confiar no código de saída:
    /// o git marca resolvido só o arquivo que mudou, e sem backup <c>.orig</c> ao lado.
    /// </summary>
    internal static GitArgs ComandoDeConflitoDoWinMerge(string repo, string exe)
    {
        var caminho = exe.Replace('\\', '/');
        var cmd = $"\"{caminho}\" -u -e -wl -wr -dl \"{Mensagens.Ler("WinMergeSeuLado")}\" -dm \"{Mensagens.Ler("WinMergeBase")}\" -dr \"{Mensagens.Ler("WinMergeEntrando")}\" -o \"$MERGED\" \"$LOCAL\" \"$BASE\" \"$REMOTE\"";
        return Git.Em(repo).Config($"mergetool.{NomeDaFerramenta}.cmd", cmd).Config($"mergetool.{NomeDaFerramenta}.trustExitCode", "false")
            .Config("mergetool.keepBackup", "false").Comando("mergetool").Opcao("-y").Opcao($"--tool={NomeDaFerramenta}")
            .ComTimeout(TimeSpan.FromHours(8));
    }

    /// <summary>
    /// (antes, depois) para a ferramenta; depois nulo = pasta de trabalho. Nulo inteiro = usar o interno.
    /// Local: antes é o HEAD, como em "Ver diff das alterações".
    /// </summary>
    async Task<Resultado<(string Antes, string? Depois)?>> RevisoesAsync(AlvoDoDiff alvo, CancellationToken cancelar)
    {
        if (alvo.Revisoes is not { } revisoes)
        {
            if (alvo.Arquivo is { } arquivo && await ForaDoGitAsync(alvo.Repo, arquivo, cancelar)) return Resultado.Ok<(string, string?)?>(null);
            return Resultado.Ok<(string, string?)?>(("HEAD", null));
        }
        foreach (var revisao in new[] { revisoes.Depois, revisoes.Antes })
            if (revisao is not null && !RevisaoSegura(revisao))
                return Resultado.Falha<(string, string?)?>(new Erro(Mensagens.Ler("DiffRevisaoInvalida"), revisao));

        if (revisoes.IncluirAntes)
        {
            var preparado = await ServicoDiff.PrepararIntervaloAsync(git, alvo.Repo, revisoes, cancelar);
            if (!preparado.EhOk) return Resultado.Falha<(string, string?)?>(preparado.Erro);
            var baseDoIntervalo = preparado.Valor.BaseDoIntervalo!;
            return Resultado.Ok<(string, string?)?>(ServicoDiff.EhArvoreVazia(baseDoIntervalo) ? null : (baseDoIntervalo, revisoes.Depois));
        }

        var antes = revisoes.Antes ?? revisoes.Depois + "^1";
        var existe = await git.ExecutarAsync(Git.Em(alvo.Repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet")
            .Opcao("--end-of-options").Argumento(antes + "^{commit}"), cancelar);
        return Resultado.Ok<(string, string?)?>(existe.EhOk ? (antes, revisoes.Depois) : null);
    }

    async Task<bool> ForaDoGitAsync(string repo, string arquivo, CancellationToken cancelar)
    {
        var status = await git.ExecutarAsync(Git.Em(repo).Opcao("--literal-pathspecs").Comando("status").Opcao("--porcelain")
            .Opcao("--untracked-files=all").Caminhos([arquivo]), cancelar);
        return status.EhOk && status.Valor.Linhas().Any(l => l.StartsWith("??", StringComparison.Ordinal));
    }

    /// <summary>A revisão vai dentro da linha de comando do TortoiseGit e do WinMerge: nada de aspas, espaços ou cara de opção.</summary>
    internal static bool RevisaoSegura(string revisao) =>
        revisao.Length > 0 && revisao[0] != '-' && !revisao.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'' or '`' or '$' or '%');

    internal static string ArgumentosDoTortoise(AlvoDoDiff alvo, string antes, string? depois)
    {
        var repo = alvo.Repo.TrimEnd('\\', '/');
        if (alvo.Arquivo is null)
            return depois is null ? FerramentasExternasDeDiff.ArgumentosDoTortoise(repo)
                : $"/command:showcompare /path:\"{repo}\" /revision1:{antes} /revision2:{depois}";
        var caminho = Path.Combine(repo, alvo.Arquivo.Replace('/', Path.DirectorySeparatorChar));
        return depois is null ? $"/command:diff /path:\"{caminho}\"" : $"/command:diff /path:\"{caminho}\" /startrev:{antes} /endrev:{depois}";
    }

    internal static GitArgs ComandoDoWinMerge(AlvoDoDiff alvo, string exe, string antes, string? depois)
    {
        var cmd = depois is null
            ? FerramentasExternasDeDiff.ComandoDoWinMerge(exe)
            : FerramentasExternasDeDiff.ComandoDoWinMerge(exe, Curta(antes), Curta(depois), direitaEditavel: false);
        var args = Git.Em(alvo.Repo).Config($"difftool.{NomeDaFerramenta}.cmd", cmd).Comando("difftool");
        if (alvo.Arquivo is null) args = args.Opcao("--dir-diff");
        args = args.Opcao("-y").Opcao($"--tool={NomeDaFerramenta}").Opcao("--end-of-options").Argumento(antes);
        if (depois is not null) args = args.Argumento(depois);
        if (alvo.Arquivo is { } arquivo) args = args.Caminhos([arquivo]);
        return args.ComTimeout(TimeSpan.FromHours(8));
    }

    static string Curta(string revisao) => revisao.Length >= 40 && revisao[..40].All(Uri.IsHexDigit) ? revisao[..9] + revisao[40..] : revisao;
}
