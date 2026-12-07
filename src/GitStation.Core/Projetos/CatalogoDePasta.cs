namespace GitStation.Core.Projetos;

/// <summary>
/// Catálogo de teste a partir de uma pasta com repositórios (<c>--projetos &lt;pasta&gt;</c>). Aceita os repositórios direto na pasta ou
/// numa subpasta por grupo (<c>web</c>, <c>framework</c>, <c>app</c>/<c>pda</c>); os demais ficam "sem grupo".
/// </summary>
public static class CatalogoDePasta
{
    static readonly Dictionary<string, string> _familiaPorPasta = new(StringComparer.OrdinalIgnoreCase)
    {
        ["web"] = Familias.Web,
        ["framework"] = Familias.Framework,
        ["app"] = Familias.App,
        ["pda"] = Familias.App,
    };

    public static CatalogoDeProjetos Criar(string pasta)
    {
        var raiz = Path.GetFullPath(pasta);
        Dictionary<string, List<string>> porGrupo = [];
        List<string> avulsos = [];
        foreach (var filha in Subpastas(raiz))
        {
            if (ConsultasGit.EhRepositorio(filha)) avulsos.Add(filha);
            else if (_familiaPorPasta.TryGetValue(Path.GetFileName(filha), out var familia))
                foreach (var neta in Subpastas(filha).Where(ConsultasGit.EhRepositorio))
                    (porGrupo.TryGetValue(familia, out var lista) ? lista : porGrupo[familia] = []).Add(neta);
        }

        var grupos = GruposDasPastas
            .Select(g => g with { Projetos = porGrupo.GetValueOrDefault(g.Familia) ?? [] })
            .ToList();
        return new CatalogoDeProjetos { Grupos = grupos, Repositorios = avulsos };
    }

    /// <summary>Um grupo por subpasta, com a lista de projetos explícita (a família só dá o tom da cor).</summary>
    public static IReadOnlyList<GrupoDeProjetos> GruposDasPastas { get; } =
    [
        new(Familias.Web, Familias.Web) { Familia = Familias.Web, Jdk = "17", DescobertaAutomatica = false },
        new(Familias.Framework, Familias.Framework) { Familia = Familias.Framework, Jdk = "17", DescobertaAutomatica = false },
        new(Familias.App, "APP / PDA") { Familia = Familias.App, Jdk = "8", DescobertaAutomatica = false },
        new(Familias.FrameworkTc, Familias.FrameworkTc) { Familia = Familias.FrameworkTc, Jdk = "8", DescobertaAutomatica = false },
    ];

    static IEnumerable<string> Subpastas(string pasta)
    {
        try
        {
            return Directory.GetDirectories(pasta).Order(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
        {
            return [];
        }
    }
}
