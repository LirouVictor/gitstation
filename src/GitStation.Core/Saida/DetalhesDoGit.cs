using System.Text.RegularExpressions;

namespace GitStation.Core.Saida;

internal static partial class DetalhesDoGit
{
    const int MaximoDeLinhas = 24;
    const int MaximoDeCaracteres = 500;
    static readonly HashSet<string> _comSaida = new(StringComparer.Ordinal)
    {
        "add", "bisect", "branch", "checkout", "cherry-pick", "clean", "clone", "commit", "fetch", "init",
        "merge", "pull", "push", "rebase", "reset", "restore", "revert", "stash", "switch", "tag", "worktree",
    };

    internal static string Contexto(GitArgs args)
    {
        var projeto = Path.GetFileName(Path.TrimEndingDirectorySeparator(args.Repositorio));
        return projeto.Length == 0 ? "Git" : OcultarCredenciais(projeto);
    }

    internal static string Comando(GitArgs args)
    {
        var argumentos = args.ArgumentosSemConfig.Select(a => OcultarCredenciais(a.Replace('\r', ' ').Replace('\n', ' ')));
        return "git " + string.Join(' ', argumentos.Select(a => a.Any(char.IsWhiteSpace) ? $"\"{a}\"" : a));
    }

    internal static void RegistrarResultado(SaidaDeOperacoes console, GitArgs args, SaidaProcesso resultado)
    {
        var contexto = Contexto(args);
        var estado = resultado.FalhaAoIniciar is not null ? Mensagens.Ler("GitNaoIniciou")
            : resultado.Expirou ? Mensagens.Ler("GitTempoLimite")
            : resultado.Cancelado ? Mensagens.Ler("GitCancelado")
            : Mensagens.Formatar("GitCodigo", resultado.CodigoDeSaida);
        var bloco = new List<string>();
        if (args.ArgumentosSemConfig.FirstOrDefault(a => !a.StartsWith('-')) is { } comando && _comSaida.Contains(comando))
            RegistrarTexto(bloco, contexto, resultado.Texto);
        RegistrarTexto(bloco, contexto, resultado.TextoErro);
        if (resultado.FalhaAoIniciar is { } falha) RegistrarTexto(bloco, contexto, falha);
        bloco.Add(Mensagens.Formatar("GitTerminou", contexto, estado, resultado.Duracao.TotalSeconds));
        // Um comando inteiro de uma vez: no lote em paralelo, a saída de outro projeto não entra no meio.
        console.EscreverDetalheGit(string.Join('\n', bloco), TipoDeLinha.Fraco);
    }

    static void RegistrarTexto(List<string> bloco, string contexto, string texto)
    {
        if (texto.Length == 0 || texto.Contains('\0')) return;
        var linhas = texto.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var linha in linhas.Take(MaximoDeLinhas))
        {
            var segura = OcultarCredenciais(linha);
            if (segura.Length > MaximoDeCaracteres) segura = segura[..MaximoDeCaracteres] + "…";
            bloco.Add($"[{contexto}] {segura}");
        }
        if (linhas.Length > MaximoDeLinhas)
            bloco.Add(Mensagens.Formatar("GitLinhasOmitidas", contexto, linhas.Length - MaximoDeLinhas));
    }

    internal static string OcultarCredenciais(string texto)
    {
        var urls = Urls().Replace(texto, m =>
        {
            var url = m.Value;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "[URL ocultada]";
            if (uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0) return url;
            return new UriBuilder(uri) { UserName = "", Password = "", Query = "", Fragment = "" }.Uri.AbsoluteUri;
        });
        urls = Cabecalhos().Replace(urls, "$1: [oculto]");
        return Tokens().Replace(urls, "[token ocultado]");
    }

    [GeneratedRegex(@"(?i)\b(?:https?|ssh)://[^\s'""<>]+")]
    private static partial Regex Urls();

    [GeneratedRegex(@"(?i)\b(authorization|proxy-authorization|cookie|set-cookie)\s*:.*$")]
    private static partial Regex Cabecalhos();

    [GeneratedRegex(@"\b(?:github_pat_|gh[pousr]_|glpat-)[\w-]+")]
    private static partial Regex Tokens();
}
