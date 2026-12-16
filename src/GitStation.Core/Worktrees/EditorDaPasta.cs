namespace GitStation.Core.Worktrees;

/// <summary>
/// Editor que abre uma pasta (worktree nova, "Abrir no editor"): o executável configurado em Configurações &gt; Caminhos ou, vazio,
/// o VS Code detectado. Os argumentos são um modelo com <c>{pasta}</c>; sem ele, a pasta vai no fim.
/// </summary>
public static class EditorDaPasta
{
    public const string PadraoDosArgumentos = "{pasta}";

    /// <summary>Erro se o executável configurado não serve (vazio vale: usa o detectado).</summary>
    public static Erro? Validar(string executavel)
    {
        if (executavel.Length == 0) return null;
        if (!Path.IsPathFullyQualified(executavel) || !string.Equals(Path.GetExtension(executavel), ".exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(executavel))
            return new Erro(Localizacao.Mensagens.Formatar("EditorNaoEncontrado", executavel), null, Localizacao.Mensagens.Ler("EditorEscolha"));
        return null;
    }

    /// <summary>Argumentos do modelo para a pasta, um por item (sem passar por shell). Aspas agrupam um argumento com espaço.</summary>
    public static IReadOnlyList<string> Argumentos(string modelo, string pasta)
    {
        var partes = Separar(string.IsNullOrWhiteSpace(modelo) ? PadraoDosArgumentos : modelo);
        var temPasta = partes.Any(p => p.Contains("{pasta}", StringComparison.OrdinalIgnoreCase));
        var argumentos = partes.Select(p => p.Replace("{pasta}", pasta, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!temPasta) argumentos.Add(pasta);
        return argumentos;
    }

    internal static List<string> Separar(string modelo)
    {
        var partes = new List<string>();
        var atual = new System.Text.StringBuilder();
        var entreAspas = false;
        var temParte = false;
        foreach (var c in modelo)
        {
            if (c == '"') { entreAspas = !entreAspas; temParte = true; }
            else if (char.IsWhiteSpace(c) && !entreAspas)
            {
                if (temParte) partes.Add(atual.ToString());
                atual.Clear();
                temParte = false;
            }
            else { atual.Append(c); temParte = true; }
        }
        if (temParte) partes.Add(atual.ToString());
        return partes;
    }
}
