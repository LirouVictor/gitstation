namespace GitStation.Core.Projetos;

/// <summary>
/// Até a 0.2.36 a pasta raiz punha os repositórios de <c>web</c>, <c>framework</c> e <c>pda</c> nos grupos de família
/// (<c>pda\framework*</c> no FRAMEWORK-TC). Hoje a raiz só descobre repositórios. Ao abrir, os grupos de família com descoberta
/// automática recebem, na própria lista, os projetos que a regra antiga lhes dava; assim nenhum grupo perde projeto.
/// </summary>
public static class MigracaoDasFamilias
{
    /// <summary>O mesmo catálogo (mesma referência) quando não há o que migrar.</summary>
    public static CatalogoDeProjetos Migrar(CatalogoDeProjetos catalogo)
    {
        if (!catalogo.Grupos.Any(PrecisaMigrar)) return catalogo;

        var porFamilia = PelaRegraAntiga(catalogo.Raiz);
        var comparador = StringComparer.OrdinalIgnoreCase;
        var grupos = catalogo.Grupos.Select(g =>
        {
            if (!PrecisaMigrar(g)) return g;
            var antigos = porFamilia.GetValueOrDefault(g.Familia, []).Where(c => !g.ProjetosExcluidos.Contains(c, comparador));
            return g with { Projetos = [.. g.Projetos.Concat(antigos).Distinct(comparador)], DescobertaAutomatica = false };
        });
        return catalogo with { Grupos = [.. grupos] };
    }

    static bool PrecisaMigrar(GrupoDeProjetos grupo) => grupo.DescobertaAutomatica && grupo.Familia.Length > 0;

    static Dictionary<string, List<string>> PelaRegraAntiga(string raiz)
    {
        var porFamilia = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(raiz)) return porFamilia;

        void Adicionar(string familia, IEnumerable<string> pastas) =>
            (porFamilia.TryGetValue(familia, out var lista) ? lista : porFamilia[familia] = [])
                .AddRange(pastas.Where(ConsultasGit.EhRepositorio).Select(ResolvedorDeProjetos.Normalizar));

        Adicionar(Familias.Web, ResolvedorDeProjetos.Subpastas(Path.Combine(raiz, "web")));
        Adicionar(Familias.Framework, ResolvedorDeProjetos.Subpastas(Path.Combine(raiz, "framework")));
        var pda = ResolvedorDeProjetos.Subpastas(Path.Combine(raiz, "pda")).ToList();
        Adicionar(Familias.App, pda.Where(p => !EhFrameworkDoApp(p)));
        Adicionar(Familias.FrameworkTc, pda.Where(EhFrameworkDoApp));
        return porFamilia;
    }

    static bool EhFrameworkDoApp(string pasta) =>
        Path.GetFileName(pasta).StartsWith("framework", StringComparison.OrdinalIgnoreCase);
}
