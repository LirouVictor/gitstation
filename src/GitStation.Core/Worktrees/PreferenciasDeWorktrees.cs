namespace GitStation.Core.Worktrees;

/// <summary>Conteúdo de <c>worktrees.json</c>: o que o usuário escolheu copiar e o que fazer depois de criar, por repositório principal.</summary>
public sealed record ArquivoDeWorktrees
{
    public Dictionary<string, List<string>> Copiar { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"editor", "pasta" ou "nada" (ids estáveis, nunca o texto traduzido).</summary>
    public string DepoisDeCriar { get; init; } = DepoisDeCriarWorktree.Editor;
}

public static class DepoisDeCriarWorktree
{
    public const string Editor = "editor";
    public const string Pasta = "pasta";
    public const string Nada = "nada";
}

/// <summary>Lista de ignorados a copiar lembrada por projeto, e a última escolha de "Depois de criar".</summary>
public sealed class PreferenciasDeWorktrees(IArmazenamento<ArquivoDeWorktrees> armazenamento)
{
    public PreferenciasDeWorktrees(PastaDeDados pasta)
        : this(new Armazenamento<ArquivoDeWorktrees>(pasta, "worktrees", padrao: () => new ArquivoDeWorktrees()))
    {
    }

    ArquivoDeWorktrees Ler() => armazenamento.Carregar().ValorOu(new ArquivoDeWorktrees());

    /// <summary>O que copiar neste repositório; nulo se o usuário ainda não escolheu (a tela sugere <c>.env</c> e afins).</summary>
    public IReadOnlyList<string>? Copiar(string principal)
    {
        var dados = Ler();
        var chave = dados.Copiar.Keys.FirstOrDefault(k => string.Equals(k.TrimEnd('\\'), principal.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
        return chave is null ? null : dados.Copiar[chave];
    }

    public string DepoisDeCriar => Ler().DepoisDeCriar;

    public Resultado<Nada> Lembrar(string principal, IReadOnlyList<string> copiar, string depoisDeCriar)
    {
        var dados = Ler();
        var lista = new Dictionary<string, List<string>>(dados.Copiar, StringComparer.OrdinalIgnoreCase) { [principal.TrimEnd('\\')] = [.. copiar] };
        return armazenamento.Salvar(dados with { Copiar = lista, DepoisDeCriar = depoisDeCriar });
    }

    /// <summary>Primeira vez num repositório: sugere os ignorados que costumam ser configuração local.</summary>
    public static bool SugerirPorPadrao(string caminho)
    {
        var nome = Path.GetFileName(caminho.TrimEnd('/', '\\'));
        return !caminho.EndsWith('/') && (nome.StartsWith(".env", StringComparison.OrdinalIgnoreCase)
            || nome.Contains(".local", StringComparison.OrdinalIgnoreCase)
            || (nome.StartsWith("appsettings.", StringComparison.OrdinalIgnoreCase) && nome.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && nome.Contains("Development", StringComparison.OrdinalIgnoreCase)));
    }
}
