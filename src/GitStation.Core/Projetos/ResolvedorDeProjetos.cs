using System.Text.RegularExpressions;

namespace GitStation.Core.Projetos;

/// <param name="Principais">Grupo principal de cada projeto, já corrigido.</param>
public sealed record ProjetosResolvidos(
    IReadOnlyList<Projeto> Projetos, IReadOnlyDictionary<string, string> Principais, IReadOnlyList<string> Avisos);

/// <summary>
/// Do catálogo para a lista de projetos: pasta raiz, repositórios avulsos, pastas de busca e regras dos grupos. A raiz e as pastas
/// de busca só descobrem repositórios (os ocultos ficam de fora); grupo é sempre um que o usuário criou.
/// </summary>
public static class ResolvedorDeProjetos
{
    /// <summary>Curingas <c>*</c> e <c>?</c>, sem diferenciar maiúsculas.</summary>
    public static bool Casa(string nome, string padrao) =>
        Regex.IsMatch(nome, "^" + Regex.Escape(padrao).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Normalizar(string caminho) => Path.GetFullPath(caminho).TrimEnd('\\');

    public static ProjetosResolvidos Resolver(CatalogoDeProjetos catalogo)
    {
        var achados = new List<string>();
        var avisos = new List<string>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ocultos = catalogo.Ocultos.ToHashSet(StringComparer.OrdinalIgnoreCase);

        void Adicionar(string caminho, bool descoberto)
        {
            try
            {
                var completo = Normalizar(caminho);
                if (descoberto && ocultos.Contains(completo)) return;
                if (ConsultasGit.EhRepositorio(completo) && vistos.Add(completo)) achados.Add(completo);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                avisos.Add($"{caminho}: {ex.Message}");
            }
        }

        foreach (var caminho in RepositoriosDaRaiz(catalogo.Raiz)) Adicionar(caminho, descoberto: true);
        // Cadastrado à mão (avulso ou num grupo) aparece mesmo que a raiz o tenha oculto.
        foreach (var caminho in catalogo.Repositorios.Concat(catalogo.Grupos.SelectMany(g => g.Projetos).Where(Path.IsPathRooted)))
            Adicionar(caminho, descoberto: false);

        var visitadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raiz in catalogo.PastasDeBusca) Buscar(raiz, c => Adicionar(c, descoberto: true), visitadas, avisos);

        var principais = new Dictionary<string, string>(catalogo.Principais, StringComparer.OrdinalIgnoreCase);
        var fontes = new Dictionary<string, FonteDaVersao>(catalogo.FontesDeVersao, StringComparer.OrdinalIgnoreCase);
        var projetos = achados.ConvertAll(a => Montar(a, catalogo, principais) with { FonteDaVersao = fontes.GetValueOrDefault(a) });
        return new(projetos, principais, avisos);
    }

    /// <summary>
    /// Repositórios da pasta raiz: as subpastas que são repositório e, nas que não são, as subpastas delas (um nível abaixo, como
    /// <c>raiz\web\loja</c>). Pastas que começam com ponto ficam de fora.
    /// </summary>
    public static IReadOnlyList<string> RepositoriosDaRaiz(string raiz)
    {
        if (string.IsNullOrWhiteSpace(raiz)) return [];
        var achados = new List<string>();
        foreach (var filha in Subpastas(raiz))
        {
            if (ConsultasGit.EhRepositorio(filha)) achados.Add(Normalizar(filha));
            else achados.AddRange(Subpastas(filha).Where(ConsultasGit.EhRepositorio).Select(Normalizar));
        }

        return achados;
    }

    /// <summary>Tudo o que a raiz e as pastas de busca encontram, ocultos inclusive: é a lista para escolher o que aparece.</summary>
    public static IReadOnlyList<string> Descobertos(CatalogoDeProjetos catalogo)
    {
        var achados = new List<string>(RepositoriosDaRaiz(catalogo.Raiz));
        var visitadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pasta in catalogo.PastasDeBusca) Buscar(pasta, achados.Add, visitadas, []);
        return [.. achados.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public static (IReadOnlyList<string> Caminhos, IReadOnlyList<string> Avisos) DescobrirRepositorios(string raiz)
    {
        var caminhos = new List<string>();
        var avisos = new List<string>();
        Buscar(raiz, caminhos.Add, new HashSet<string>(StringComparer.OrdinalIgnoreCase), avisos, pararNoRepositorio: true);
        return (caminhos.Order(StringComparer.OrdinalIgnoreCase).ToArray(), avisos);
    }

    static Projeto Montar(string caminho, CatalogoDeProjetos catalogo, Dictionary<string, string> principais)
    {
        var nome = Path.GetFileName(caminho);
        var doProjeto = catalogo.Grupos
            .Where(g => PorRegra(g, caminho, nome) && !g.ProjetosExcluidos.Contains(caminho, StringComparer.OrdinalIgnoreCase))
            .ToList();
        string[] grupos = [.. doProjeto.Select(g => g.Id)];
        var familia = doProjeto.Find(g => g.Familia.Length > 0)?.Familia ?? "";
        var principal = principais.TryGetValue(caminho, out var salvo) && grupos.Contains(salvo)
            ? salvo
            : grupos.FirstOrDefault() ?? GruposEspeciais.SemGrupo;

        principais[caminho] = principal;
        return new Projeto(nome, caminho, grupos) { GrupoPrincipal = principal, Familia = familia };
    }

    static bool PorRegra(GrupoDeProjetos grupo, string caminho, string nome) =>
        grupo.Projetos.Any(p => p.Equals(caminho, StringComparison.OrdinalIgnoreCase) || p.Equals(nome, StringComparison.OrdinalIgnoreCase)) ||
        grupo.Padroes.Any(p => Casa(nome, p));

    internal static IEnumerable<string> Subpastas(string pasta)
    {
        try
        {
            return Directory.Exists(pasta)
                ? Directory.GetDirectories(pasta).Where(p => !Path.GetFileName(p).StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase)
                : [];
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    // Continua dentro dos repositórios (aninhados e submódulos); não entra em .git nem segue junções.
    static void Buscar(string pasta, Action<string> adicionar, HashSet<string> visitadas, List<string> avisos, bool pararNoRepositorio = false)
    {
        try
        {
            var caminho = Normalizar(pasta);
            if (Path.GetFileName(caminho).Equals(".git", StringComparison.OrdinalIgnoreCase) || !visitadas.Add(caminho)) return;
            if (File.GetAttributes(caminho).HasFlag(FileAttributes.ReparsePoint)) return;
            if (ConsultasGit.EhRepositorio(caminho))
            {
                adicionar(caminho);
                if (pararNoRepositorio) return;
            }
            foreach (var filha in Directory.GetDirectories(caminho)) Buscar(filha, adicionar, visitadas, avisos, pararNoRepositorio);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException)
        {
            avisos.Add($"Busca: {pasta}: {ex.Message}");
        }
    }
}
