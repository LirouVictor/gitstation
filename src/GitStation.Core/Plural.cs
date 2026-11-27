namespace GitStation.Core;

/// <summary>Contagem com a palavra concordando: "1 arquivo", "3 arquivos". Substitui o "arquivo(s)" nas mensagens.</summary>
public static class Plural
{
    /// <param name="plural">Forma plural, quando não é só acrescentar "s" (ex.: "branches", "commits enviados").</param>
    public static string De(int quantidade, string singular, string? plural = null) =>
        $"{quantidade} {(quantidade == 1 ? singular : plural ?? singular + "s")}";
}
