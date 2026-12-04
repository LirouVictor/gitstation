using System.Text.RegularExpressions;

namespace GitStation.Core.Projetos;

/// <summary>Famílias técnicas do modo beta. Sobrevivem à troca de nome do grupo.</summary>
public static class Familias
{
    public const string Web = "WEB";
    public const string Framework = "FRAMEWORK";
    public const string App = "APP";
    public const string FrameworkTc = "FRAMEWORK-TC";

    public static IReadOnlyList<string> Todas { get; } = [Web, Framework, App, FrameworkTc];
}

public static class GruposEspeciais
{
    public const string Todos = "TODOS";
    public const string SemGrupo = "SEM-GRUPO";
}

/// <param name="Id">Fixo; o nome pode mudar.</param>
/// <param name="Familia">Família técnica; vazia em grupos criados pelo usuário.</param>
/// <param name="DescobertaAutomatica">Recebe os projetos que a descoberta por pasta raiz associa à família.</param>
public sealed record GrupoDeProjetos(string Id, string Nome)
{
    public string Cor { get; init; } = "";

    public string Jdk { get; init; } = "";

    public string Goals { get; init; } = "clean {modo}";

    /// <summary>Caminhos absolutos ou nomes de projeto.</summary>
    public IReadOnlyList<string> Projetos { get; init; } = [];

    public IReadOnlyList<string> ProjetosExcluidos { get; init; } = [];

    /// <summary>Padrões de nome com <c>*</c> e <c>?</c>.</summary>
    public IReadOnlyList<string> Padroes { get; init; } = [];

    public string Familia { get; init; } = "";

    public bool DescobertaAutomatica { get; init; } = true;
}

/// <summary>Formato próprio do GitStation (<c>projetos.json</c>). As instalações anteriores têm catálogos próprios.</summary>
public sealed record CatalogoDeProjetos
{
    /// <summary>Sem raiz por padrão: os projetos vêm dos grupos, das pastas de busca e dos repositórios avulsos.</summary>
    public const string RaizPadrao = "";

    /// <summary>Pasta com <c>web</c>, <c>framework</c> e <c>pda</c>; vazia desliga essa descoberta.</summary>
    public string Raiz { get; init; } = "";

    public bool ModoBeta { get; init; }

    public IReadOnlyList<GrupoDeProjetos> Grupos { get; init; } = [];

    public IReadOnlyList<string> PastasDeBusca { get; init; } = [];

    public IReadOnlyList<string> Repositorios { get; init; } = [];

    public IReadOnlyDictionary<string, FonteDaVersao> FontesDeVersao { get; init; } = new Dictionary<string, FonteDaVersao>();

    public CatalogoDeProjetos DefinirFonteDaVersao(string projeto, FonteDaVersao? fonte) =>
        DefinirFontesDaVersao([projeto], fonte);

    public CatalogoDeProjetos DefinirFontesDaVersao(IEnumerable<string> projetos, FonteDaVersao? fonte)
    {
        var fontes = new Dictionary<string, FonteDaVersao>(FontesDeVersao, StringComparer.OrdinalIgnoreCase);
        foreach (var projeto in projetos)
        {
            if (fonte is null) fontes.Remove(projeto);
            else fontes[projeto] = fonte;
        }
        return this with { FontesDeVersao = fontes };
    }

    /// <summary>Caminho do projeto para o id do grupo principal.</summary>
    public IReadOnlyDictionary<string, string> Principais { get; init; } = new Dictionary<string, string>();

    public static CatalogoDeProjetos Padrao() => new()
    {
        Raiz = RaizPadrao,
        Grupos =
        [
            new(Familias.Web, Familias.Web) { Familia = Familias.Web, Jdk = "17" },
            new(Familias.Framework, Familias.Framework) { Familia = Familias.Framework, Jdk = "17" },
            new(Familias.App, "APP / PDA") { Familia = Familias.App, Jdk = "8" },
            new(Familias.FrameworkTc, Familias.FrameworkTc) { Familia = Familias.FrameworkTc, Jdk = "8" },
        ],
    };

    public GrupoDeProjetos? Obter(string id) => Grupos.FirstOrDefault(g => g.Id == id);

    public string NomeDoGrupo(string id) => id == GruposEspeciais.SemGrupo ? "Sem grupo" : Obter(id)?.Nome ?? id;

    public CatalogoDeProjetos AdicionarAoGrupo(string nome, IReadOnlyList<string> caminhos)
    {
        nome = nome.Trim();
        if (nome.Length == 0 || caminhos.Count == 0) return this;
        var grupos = Grupos.ToList();
        var indice = grupos.FindIndex(g => g.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase));
        if (indice < 0)
            grupos.Add(new GrupoDeProjetos(Guid.NewGuid().ToString("N"), nome) { Projetos = caminhos.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() });
        else
        {
            var grupo = grupos[indice];
            grupos[indice] = grupo with
            {
                Projetos = grupo.Projetos.Concat(caminhos).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                ProjetosExcluidos = [.. grupo.ProjetosExcluidos.Except(caminhos, StringComparer.OrdinalIgnoreCase)],
            };
        }
        return this with { Grupos = grupos };
    }

    public CatalogoDeProjetos EditarGrupo(string id, string nome, IReadOnlyList<Projeto> conhecidos, IReadOnlyList<string> membros)
    {
        var anterior = Obter(id) ?? new GrupoDeProjetos(id, nome);
        var comparador = StringComparer.OrdinalIgnoreCase;
        var selecionados = membros.ToHashSet(comparador);
        var idsConhecidos = conhecidos.SelectMany(p => new[] { p.Caminho, p.Nome }).ToHashSet(comparador);
        var caminhosMantidos = anterior.Projetos.Where(p => !idsConhecidos.Contains(p));
        var membrosAtuais = conhecidos.Where(p => p.Grupos.Contains(id)).Select(p => p.Caminho);
        var removidos = membrosAtuais.Except(selecionados, comparador).ToArray();
        var temRegra = anterior.Padroes.Count > 0 || (anterior.DescobertaAutomatica && anterior.Familia.Length > 0);
        var atualizado = anterior with
        {
            Nome = nome.Trim(),
            Projetos = caminhosMantidos.Concat(membros).Distinct(comparador).ToArray(),
            ProjetosExcluidos = anterior.ProjetosExcluidos.Concat(temRegra ? removidos : []).Except(selecionados, comparador).ToArray(),
        };
        return this with
        {
            Grupos = Obter(id) is null ? [.. Grupos, atualizado] : [.. Grupos.Select(g => g.Id == id ? atualizado : g)],
            Repositorios = Repositorios.Concat(removidos).Distinct(comparador).ToArray(),
        };
    }

    public CatalogoDeProjetos ExcluirGrupo(string id)
    {
        if (Obter(id) is not { } grupo) return this;
        return this with
        {
            Grupos = [.. Grupos.Where(g => g.Id != id)],
            Repositorios = Repositorios.Concat(grupo.Projetos.Where(Path.IsPathRooted)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        };
    }

    /// <summary>Nulo se o catálogo pode ser gravado.</summary>
    public Erro? Validar()
    {
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>();
        foreach (var grupo in Grupos)
        {
            if (string.IsNullOrWhiteSpace(grupo.Nome) || !nomes.Add(grupo.Nome.Trim()) || !IdValido(grupo.Id) || !ids.Add(grupo.Id))
                return new Erro("Grupo inválido", $"Nomes e identificadores de grupos devem ser válidos e únicos: \"{grupo.Nome}\".");
            if (grupo.Projetos.Concat(grupo.Padroes).Any(string.IsNullOrWhiteSpace))
                return new Erro("Grupo inválido", $"O grupo \"{grupo.Nome}\" tem projeto ou padrão vazio.");
            if (grupo.Cor.Length > 0 && !Regex.IsMatch(grupo.Cor, "^#[0-9a-fA-F]{6}$"))
                return new Erro("Cor inválida", $"A cor do grupo \"{grupo.Nome}\" deve ser #RRGGBB, ou vazia para acompanhar o tema.");
        }

        return PastasDeBusca.Concat(Repositorios).Any(p => !Path.IsPathRooted(p))
            ? new Erro("Caminho inválido", "Pastas de busca e repositórios precisam de caminho absoluto.")
            : null;
    }

    static bool IdValido(string id) =>
        Regex.IsMatch(id, "^[A-Za-z0-9-]+$") && id is not GruposEspeciais.Todos and not GruposEspeciais.SemGrupo;
}
