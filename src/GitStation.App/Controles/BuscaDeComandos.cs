using System.Globalization;
using System.Text;
using GitStation.Core.Comandos;

namespace GitStation.App.Controles;

/// <summary>Uma linha da paleta. Bloqueada, aparece apagada com o motivo e não executa.</summary>
public sealed record ItemDaPaleta(IComando Comando, string? Motivo)
{
    public bool Bloqueado => Motivo is not null;
}

/// <summary>
/// Busca da paleta Ctrl+K: sem acento, sem caixa, todas as palavras precisam casar com o texto ou o grupo.
/// Diferente de <see cref="ICatalogoDeComandos.Buscar"/>, mantém os comandos bloqueados na lista (por último),
/// porque a paleta explica por que eles não rodam.
/// </summary>
public static class BuscaDeComandos
{
    public static IReadOnlyList<ItemDaPaleta> Filtrar(IEnumerable<IComando> comandos, string? texto)
    {
        var palavras = Normalizar(texto ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return
        [
            .. comandos
                .Select(c => (Comando: c, Alvo: Normalizar($"{c.Texto} {c.Grupo}")))
                .Where(c => palavras.All(c.Alvo.Contains))
                .Select(c => new ItemDaPaleta(c.Comando, c.Comando.PodeExecutar() ? null : "Indisponível no momento"))
                .OrderBy(i => i.Bloqueado)
                .ThenBy(i => palavras.Length > 0 && !Normalizar(i.Comando.Texto).StartsWith(palavras[0], StringComparison.Ordinal))
                .ThenBy(i => Prioridade(i.Comando.Grupo)),
        ];
    }

    // Sem busca, o que se usa no dia a dia vem antes; os temas (uma dúzia de itens) ficavam no topo por ordem de registro.
    static readonly string[] _ordemDosGrupos = ["Git", "Projeto", "Branch", "Mais", "Ferramentas", "Janela", "Configurações", "Geral", "Aparência", "Tema"];

    static int Prioridade(string grupo) => Array.IndexOf(_ordemDosGrupos, grupo) is var i and >= 0 ? i : _ordemDosGrupos.Length - 2;

    public static string Normalizar(string texto)
    {
        var saida = new StringBuilder(texto.Length);
        foreach (var letra in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letra) != UnicodeCategory.NonSpacingMark)
                saida.Append(char.ToLowerInvariant(letra));
        }

        return saida.ToString();
    }

}
