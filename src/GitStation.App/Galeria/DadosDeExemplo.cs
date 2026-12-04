using GitStation.Core;
using GitStation.Core.Estado;
using GitStation.Core.Projetos;

namespace GitStation.App.Galeria;

/// <summary>Catalogo e situacoes de mentira da galeria da janela principal: nenhum repositorio real e lido.</summary>
public sealed class ConfiguracaoDeExemplo : IConfiguracaoDeProjetos
{
    static readonly (string Nome, string Familia)[] _projetos =
    [
        ("loja-core", Familias.Web), ("loja-web", Familias.Web), ("loja-dados", Familias.Web),
        ("framework-core", Familias.Framework), ("framework-web", Familias.Framework), ("framework-util", Familias.Framework),
        ("loja-app", Familias.App), ("framework-tc", Familias.FrameworkTc), ("projeto-avulso", ""),
    ];

    public ConfiguracaoDeExemplo()
    {
        var padrao = CatalogoDeProjetos.Padrao();
        Catalogo = padrao;
        Projetos =
        [
            .. _projetos.Select(p =>
            {
                var grupo = padrao.Grupos.FirstOrDefault(g => g.Familia == p.Familia && p.Familia.Length > 0);
                return new Projeto(p.Nome, @"C:\exemplo\" + p.Nome, grupo is null ? [] : [grupo.Id])
                {
                    GrupoPrincipal = grupo?.Id ?? GruposEspeciais.SemGrupo,
                    Familia = p.Familia,
                };
            }),
        ];
    }

    public event EventHandler? Alterado { add { } remove { } }

    public bool Ligado { get; private set; }

    public CatalogoDeProjetos Catalogo { get; }

    public IReadOnlyList<Projeto> Projetos { get; }

    public string Aviso => "";

    public Resultado<Nada> Salvar(CatalogoDeProjetos catalogo) => Resultado.Ok();

    public Resultado<Nada> SalvarModoBeta(bool ligado)
    {
        Ligado = ligado;
        return Resultado.Ok();
    }

    public Resultado<Nada> SalvarRaiz(string raiz) => Resultado.Ok();
}

/// <summary>Uma situacao para cada tipo de linha que a grade sabe mostrar.</summary>
public sealed class LeitorDeExemplo : ILeitorDeSituacao
{
    public Task<IReadOnlyList<SituacaoDoProjeto>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var exemplos = new ConfiguracaoDeExemplo().Projetos;
        EstadoDoProjeto[] estados =
        [
            new(exemplos[0]) { Branch = "develop", TemUpstream = true },
            new(exemplos[1]) { Branch = "feature/TKT-1234-filtro", Alteracoes = 3, NaoVersionados = 1, TemUpstream = true, Ahead = 2, Behind = 1 },
            new(exemplos[2]) { Branch = "main", TemUpstream = true, Behind = 4 },
            new(exemplos[3]) { Branch = "", Detached = true, Head = "a1b2c3d", NaoVersionados = 2 },
            new(exemplos[4]) { Branch = "release-9.4", TemUpstream = true },
            new(exemplos[5]) { Branch = "feature/TKT-77", Operacao = "rebase em andamento", Alteracoes = 1, TemUpstream = true, Ahead = 1 },
            new(exemplos[6]) { Branch = "develop", TemUpstream = true },
            new(exemplos[7]) { Branch = "develop", Falha = "pasta não encontrada" },
            new(exemplos[8]) { Branch = "master" },
        ];
        string[] versoes = ["9.4.1", "9.4.1", "9.4.0", "9.3.8", "9.4.1", "9.4.1", "2.1.0", "", "1.0.0"];
        var porNome = estados.Select((e, i) => new SituacaoDoProjeto(e, versoes[i])).ToDictionary(s => s.Projeto.Nome, StringComparer.Ordinal);
        return Task.FromResult<IReadOnlyList<SituacaoDoProjeto>>([.. projetos.Select(p =>
            porNome.TryGetValue(p.Nome, out var situacao) ? situacao with { Estado = situacao.Estado with { Projeto = p } }
                : new SituacaoDoProjeto(new EstadoDoProjeto(p), ""))]);
    }
}
