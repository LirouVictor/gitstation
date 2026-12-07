using System.Globalization;
using System.Text;
using GitStation.Core.Comandos;
using GitStation.App.Localizacao;

namespace GitStation.App.Controles;

/// <summary>Uma linha da paleta. Bloqueada, aparece apagada com o motivo e não executa.</summary>
public sealed record ItemDaPaleta(IComando Comando, string? Motivo)
{
    public bool Bloqueado => Motivo is not null;

    public string Grupo => BuscaDeComandos.NomeDoGrupo(Comando.Grupo);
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
                .Select(c => (Comando: c, Alvo: Normalizar($"{c.Texto} {NomeDoGrupo(c.Grupo)}")))
                .Where(c => palavras.All(c.Alvo.Contains))
                .Select(c => new ItemDaPaleta(c.Comando, c.Comando.PodeExecutar() ? null : Textos.Ler("PaletaIndisponivel")))
                .OrderBy(i => i.Bloqueado)
                .ThenBy(i => palavras.Length > 0 && !Normalizar(i.Comando.Texto).StartsWith(palavras[0], StringComparison.Ordinal))
                .ThenBy(i => Prioridade(i.Comando.Grupo)),
        ];
    }

    // Sem busca, o que se usa no dia a dia vem antes; os temas (uma dúzia de itens) ficavam no topo por ordem de registro.
    // Os grupos são identificadores (Comando.Grupo); a tela mostra NomeDoGrupo.
    static readonly string[] _ordemDosGrupos = ["Git", "Projeto", "Branch", "Mais", "Ferramentas", "Janela", "Configuracoes", "Geral", "Aparencia", "Tema"];

    static int Prioridade(string grupo) => Array.IndexOf(_ordemDosGrupos, grupo) is var i and >= 0 ? i : _ordemDosGrupos.Length - 2;

    /// <summary>Nome do grupo no idioma da interface; grupo desconhecido aparece como veio.</summary>
    public static string NomeDoGrupo(string grupo) => grupo switch
    {
        "Projeto" => Textos.Ler("GrupoCmdProjeto"),
        "Mais" => Textos.Ler("GrupoCmdMais"),
        "Ferramentas" => Textos.Ler("GrupoCmdFerramentas"),
        "Janela" => Textos.Ler("GrupoCmdJanela"),
        "Configuracoes" => Textos.Ler("GrupoCmdConfiguracoes"),
        "Geral" => Textos.Ler("GrupoCmdGeral"),
        "Aparencia" => Textos.Ler("GrupoCmdAparencia"),
        "Tema" => Textos.Ler("GrupoCmdTema"),
        _ => grupo,
    };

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
