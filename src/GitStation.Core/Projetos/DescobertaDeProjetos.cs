namespace GitStation.Core.Projetos;

/// <summary>
/// Troca da pasta raiz: os projetos que já estão nos grupos de família (pelo caminho) são procurados de novo
/// pelo nome da pasta na nova raiz e trocam de caminho; os demais grupos e projetos ficam como estão.
/// </summary>
public static class DescobertaDeProjetos
{
    const int Profundidade = 12;

    static readonly HashSet<string> _pastasIgnoradas = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin",
        "System Volume Information", "Recovery", "PerfLogs",
    };

    /// <summary>Nome da pasta para o id do grupo, tirado dos caminhos já salvos nos grupos de família.</summary>
    public static IReadOnlyDictionary<string, string> NomesConhecidos(CatalogoDeProjetos catalogo)
    {
        var nomes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var grupo in catalogo.Grupos.Where(g => g.Familia.Length > 0))
            foreach (var caminho in grupo.Projetos.Where(Path.IsPathRooted))
                nomes.TryAdd(NomeDaPasta(caminho), grupo.Id);
        return nomes;
    }

    /// <summary>Os projetos reencontrados na nova raiz trocam de caminho; os demais grupos e projetos ficam como estão.</summary>
    public static CatalogoDeProjetos Redescobrir(CatalogoDeProjetos catalogo, string raiz)
    {
        var conhecidos = NomesConhecidos(catalogo);
        var achados = new List<string>();
        if (conhecidos.Count > 0) Varrer(raiz, 0, conhecidos, achados);
        var reencontrados = achados.Select(NomeDaPasta).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var grupos = catalogo.Grupos.Select(g =>
        {
            var mantidos = g.Projetos.Where(p => !(Path.IsPathRooted(p) && reencontrados.Contains(NomeDaPasta(p))));
            var novos = achados.Where(c => conhecidos[NomeDaPasta(c)] == g.Id);
            return g with { Projetos = [.. mantidos.Concat(novos).Distinct(StringComparer.OrdinalIgnoreCase)] };
        });
        return catalogo with { Raiz = raiz, Grupos = [.. grupos] };
    }

    static string NomeDaPasta(string caminho) => Path.GetFileName(caminho.TrimEnd('\\', '/'));

    static void Varrer(string pasta, int nivel, IReadOnlyDictionary<string, string> conhecidos, List<string> achados)
    {
        if (ConsultasGit.EhRepositorio(pasta))
        {
            if (conhecidos.ContainsKey(NomeDaPasta(pasta))) achados.Add(ResolvedorDeProjetos.Normalizar(pasta));
            return;
        }

        if (nivel >= Profundidade) return;
        foreach (var filha in Filhas(pasta)) Varrer(filha, nivel + 1, conhecidos, achados);
    }

    static List<string> Filhas(string pasta)
    {
        try
        {
            return Directory.GetDirectories(pasta).Where(Visitavel).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    static bool Visitavel(string pasta)
    {
        var nome = Path.GetFileName(pasta);
        return !nome.StartsWith('.') && !_pastasIgnoradas.Contains(nome) && !File.GetAttributes(pasta).HasFlag(FileAttributes.ReparsePoint);
    }
}
