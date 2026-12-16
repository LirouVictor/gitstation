using GitStation.Core.Configuracoes;
using GitStation.Core.Worktrees;

namespace GitStation.Core.Diff;

internal static class FerramentaPersonalizada
{
    const string Nome = "gitstation-custom";
    const string Padrao = "{left} {right}";

    public static Erro? Validar(ConfigDeCaminhos opcoes)
    {
        if (string.IsNullOrWhiteSpace(opcoes.ExecutavelDiff) || EditorDaPasta.Validar(opcoes.ExecutavelDiff) is not null)
            return new Erro(Mensagens.Ler("DiffExeInvalido"));
        if (FerramentasExternasDeDiff.Identificar(opcoes.ExecutavelDiff) != FerramentasDeDiff.Personalizada) return null;
        if (!string.IsNullOrWhiteSpace(opcoes.ArgumentosDiff) && !ModeloValido(opcoes.ArgumentosDiff, false))
            return new Erro(Mensagens.Ler("DiffModeloInvalido"));
        if (!string.IsNullOrWhiteSpace(opcoes.ArgumentosConflito) && !ModeloValido(opcoes.ArgumentosConflito, true))
            return new Erro(Mensagens.Ler("ConflitoModeloInvalido"));
        return null;
    }

    static bool ModeloValido(string modelo, bool conflito)
    {
        if (modelo.Count(c => c == '"') % 2 != 0 || modelo.Any(char.IsControl)) return false;
        var partes = EditorDaPasta.Separar(modelo);
        string[] obrigatorios = conflito ? ["{local}", "{remote}", "{merged}"] : ["{left}", "{right}"];
        return obrigatorios.All(partes.Contains) && partes.All(p => obrigatorios.Contains(p) || (conflito && p == "{base}")
            || (!p.Contains('{') && !p.Contains('}')));
    }

    // O Git avalia .cmd no sh. Só os marcadores conhecidos viram variáveis. Todo o resto é literal.
    internal static string Comando(string exe, string modelo)
    {
        static string Literal(string texto) => "'" + texto.Replace("'", "'\\''") + "'";
        var partes = EditorDaPasta.Separar(string.IsNullOrWhiteSpace(modelo) ? Padrao : modelo);
        return Literal(exe.Replace('\\', '/')) + " " + string.Join(" ", partes.Select(p => p switch
        {
            "{left}" or "{local}" => "\"$LOCAL\"",
            "{right}" or "{remote}" => "\"$REMOTE\"",
            "{base}" => "\"$BASE\"",
            "{merged}" => "\"$MERGED\"",
            _ => Literal(p),
        }));
    }

    public static GitArgs Comparar(ConfigDeCaminhos opcoes, AlvoDoDiff alvo, string antes, string? depois)
    {
        var args = Git.Em(alvo.Repo).Opcao("--literal-pathspecs")
            .Config($"difftool.{Nome}.cmd", Comando(opcoes.ExecutavelDiff, opcoes.ArgumentosDiff))
            .Comando("difftool").Opcao("-y").Opcao("--trust-exit-code").Opcao($"--tool={Nome}")
            .Opcao("--end-of-options").Argumento(antes);
        if (depois is not null) args = args.Argumento(depois);
        if (alvo.Arquivo is { } arquivo) args = args.Caminhos([arquivo]);
        return args.ComTimeout(TimeSpan.FromHours(8));
    }

    public static GitArgs Resolver(ConfigDeCaminhos opcoes, string repo) =>
        Git.Em(repo).Config($"mergetool.{Nome}.cmd", Comando(opcoes.ExecutavelDiff, opcoes.ArgumentosConflito))
            .Config($"mergetool.{Nome}.trustExitCode", "false")
            .Comando("mergetool").Opcao("-y").Opcao($"--tool={Nome}").ComTimeout(TimeSpan.FromHours(8));
}
