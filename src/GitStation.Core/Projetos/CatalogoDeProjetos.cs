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
/// <param name="Familia">Família técnica dos grupos antigos (só dá o tom da cor); vazia em grupos criados pelo usuário.</param>
/// <param name="DescobertaAutomatica">
/// Formato antigo: o grupo de família recebia o que a pasta raiz achava em <c>web</c>, <c>framework</c> e <c>pda</c>. A
/// <see cref="MigracaoDasFamilias"/> passa esses projetos para a lista do grupo e desliga a chave; a raiz não atribui grupo.
/// </param>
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

    /// <summary>Pasta com os repositórios nas subpastas ou um nível abaixo; vazia desliga essa descoberta.</summary>
    public string Raiz { get; init; } = "";

    /// <summary>Repositórios que a raiz ou as pastas de busca acham e o usuário escolheu não mostrar (caminhos completos).</summary>
    public IReadOnlyList<string> Ocultos { get; init; } = [];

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

    /// <summary>Sem grupos: os grupos são só os que o usuário cria.</summary>
    public static CatalogoDeProjetos Padrao() => new() { Raiz = RaizPadrao };

    public GrupoDeProjetos? Obter(string id) => Grupos.FirstOrDefault(g => g.Id == id);

    /// <summary>
    /// Dos repositórios <paramref name="considerados"/> (o que a raiz ou a busca acharam), oculta os que não estão em
    /// <paramref name="mostrados"/> e volta a mostrar os outros. Ocultos fora dessa lista ficam como estão.
    /// </summary>
    public CatalogoDeProjetos ComOcultos(IReadOnlyCollection<string> considerados, IReadOnlyCollection<string> mostrados)
    {
        var comparador = StringComparer.OrdinalIgnoreCase;
        var visiveis = mostrados.ToHashSet(comparador);
        var lista = considerados.ToHashSet(comparador);
        return this with
        {
            Ocultos = [.. Ocultos.Where(o => !lista.Contains(o)).Concat(considerados.Where(c => !visiveis.Contains(c))).Distinct(comparador)],
        };
    }

    /// <summary>
    /// Tira o projeto do catálogo: das listas explícitas, dos grupos e da fonte de versão. Se ele veio da raiz ou de uma
    /// pasta de busca (<paramref name="descoberto"/>), também entra nos ocultos; senão a próxima leitura o traria de volta.
    /// </summary>
    public CatalogoDeProjetos SemProjeto(string caminho, bool descoberto)
    {
        bool Diferente(string outro) => !outro.Equals(caminho, StringComparison.OrdinalIgnoreCase);
        return DefinirFonteDaVersao(caminho, null) with
        {
            Repositorios = [.. Repositorios.Where(Diferente)],
            Grupos = [.. Grupos.Select(g => g with { Projetos = [.. g.Projetos.Where(Diferente)] })],
            PastasDeBusca = [.. PastasDeBusca.Where(Diferente)],
            Ocultos = descoberto && Ocultos.All(Diferente) ? [.. Ocultos, caminho] : Ocultos,
        };
    }

    public string NomeDoGrupo(string id) => id == GruposEspeciais.SemGrupo ? Mensagens.Ler("GrupoSemGrupo") : Obter(id)?.Nome ?? id;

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
        var temRegra = anterior.Padroes.Count > 0;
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

    /// <summary>
    /// Leva o grupo para <paramref name="novaPosicao"/> (índice na lista final). A ordem dos grupos é a da lateral, da grade agrupada
    /// e de Configurações. Grupo inexistente ou posição fora da lista devolve o mesmo catálogo.
    /// </summary>
    public CatalogoDeProjetos MoverGrupo(string id, int novaPosicao)
    {
        var grupos = Grupos.ToList();
        var atual = grupos.FindIndex(g => g.Id == id);
        if (atual < 0 || novaPosicao < 0 || novaPosicao >= grupos.Count || atual == novaPosicao) return this;
        var grupo = grupos[atual];
        grupos.RemoveAt(atual);
        grupos.Insert(novaPosicao, grupo);
        return this with { Grupos = grupos };
    }

    /// <summary>Nulo se o catálogo pode ser gravado.</summary>
    public Erro? Validar()
    {
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>();
        foreach (var grupo in Grupos)
        {
            if (string.IsNullOrWhiteSpace(grupo.Nome) || !nomes.Add(grupo.Nome.Trim()) || !IdValido(grupo.Id) || !ids.Add(grupo.Id))
                return new Erro(Mensagens.Ler("GrupoInvalido"), Mensagens.Formatar("GrupoNomesUnicos", grupo.Nome));
            if (grupo.Projetos.Concat(grupo.Padroes).Any(string.IsNullOrWhiteSpace))
                return new Erro(Mensagens.Ler("GrupoInvalido"), Mensagens.Formatar("GrupoProjetoVazio", grupo.Nome));
            if (grupo.Cor.Length > 0 && !Regex.IsMatch(grupo.Cor, "^#[0-9a-fA-F]{6}$"))
                return new Erro(Mensagens.Ler("GrupoCorInvalida"), Mensagens.Formatar("GrupoCorFormato", grupo.Nome));
        }

        return PastasDeBusca.Concat(Repositorios).Concat(Ocultos).Any(p => !Path.IsPathRooted(p))
            ? new Erro(Mensagens.Ler("ProjetosCaminhoInvalido"), Mensagens.Ler("ProjetosCaminhoAbsoluto"))
            : null;
    }

    static bool IdValido(string id) =>
        Regex.IsMatch(id, "^[A-Za-z0-9-]+$") && id is not GruposEspeciais.Todos and not GruposEspeciais.SemGrupo;
}
