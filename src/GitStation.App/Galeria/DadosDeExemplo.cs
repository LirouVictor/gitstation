using GitStation.Core;
using GitStation.Core.Estado;
using GitStation.Core.Localizacao;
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

    static readonly string[] _worktrees = ["hotfix-frete", "revisao-pr-412"];

    public ConfiguracaoDeExemplo(bool comWorktrees = false)
    {
        var padrao = CatalogoDeProjetos.Padrao() with { Grupos = CatalogoDePasta.GruposDasPastas };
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
        var web = Projetos[1];
        Worktrees = !comWorktrees ? [] :
        [
            .. _worktrees.Select(n => new Projeto(n, @"C:\exemplo\loja-web.worktrees\" + n, web.Grupos)
            {
                GrupoPrincipal = web.GrupoPrincipal, Familia = web.Familia, WorktreeDe = web.Caminho,
            }),
        ];
    }

    /// <summary>Na galeria principal, duas worktrees sob a loja-web, para mostrar as sub-linhas.</summary>
    public IReadOnlyList<Projeto> Worktrees { get; }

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

    public Resultado<Nada> SalvarRaiz(string raiz, IReadOnlyCollection<string> encontrados, IReadOnlyCollection<string> mostrados) => Resultado.Ok();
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
            // Os mesmos textos que o LeitorDeEstado gravaria, no idioma da interface.
            new(exemplos[5]) { Branch = "feature/TKT-77", Operacao = Mensagens.Ler("EmAndamentoRebase"), Alteracoes = 1, TemUpstream = true, Ahead = 1 },
            new(exemplos[6]) { Branch = "develop", TemUpstream = true },
            new(exemplos[7]) { Branch = "develop", Falha = Mensagens.Ler("EstadoPastaNaoEncontrada") },
            new(exemplos[8]) { Branch = "master" },
            new(new Projeto("hotfix-frete", "")) { Branch = "hotfix/frete", Alteracoes = 2, TemUpstream = true, Ahead = 1 },
            new(new Projeto("revisao-pr-412", "")) { Branch = "feature/TKT-412-cupom", TemUpstream = true },
        ];
        string[] versoes = ["9.4.1", "9.4.1", "9.4.0", "9.3.8", "9.4.1", "9.4.1", "2.1.0", "", "1.0.0", "9.4.1", "9.4.1"];
        var porNome = estados.Select((e, i) => new SituacaoDoProjeto(e, versoes[i])).ToDictionary(s => s.Projeto.Nome, StringComparer.Ordinal);
        return Task.FromResult<IReadOnlyList<SituacaoDoProjeto>>([.. projetos.Select(p =>
            porNome.TryGetValue(p.Nome, out var situacao) ? situacao with { Estado = situacao.Estado with { Projeto = p } }
                : new SituacaoDoProjeto(new EstadoDoProjeto(p), ""))]);
    }
}

/// <summary>Último commit de mentira para a opção Linhas detalhadas na galeria (os caminhos de exemplo não existem).</summary>
public sealed class LeitorDeUltimoCommitDeExemplo(TimeProvider? relogio = null) : ILeitorDeUltimoCommit
{
    static readonly (string Autor, string Assunto, int Minutos)[] _commits =
    [
        ("Ana Souza", "Ajusta o cálculo do frete por região", 14), ("Bruno Lima", "Filtro de pedidos por status", 130),
        ("Carla Dias", "Atualiza dependências do build", 60 * 26), ("Diego Rocha", "Corrige data no relatório mensal", 60 * 24 * 3),
        ("Ana Souza", "Prepara a versão 9.4.1", 60 * 5), ("Bruno Lima", "Rebase da tela de clientes", 45),
        ("Carla Dias", "Ícones novos no menu", 60 * 24 * 9), ("Diego Rocha", "Remove código morto do cadastro", 60 * 24 * 40),
    ];

    public Task<IReadOnlyDictionary<string, UltimoCommit>> LerTodosAsync(IReadOnlyList<Projeto> projetos, CancellationToken cancelar = default)
    {
        var agora = (relogio ?? TimeProvider.System).GetUtcNow();
        var lidos = new Dictionary<string, UltimoCommit>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < projetos.Count && i < _commits.Length; i++)
        {
            var (autor, assunto, minutos) = _commits[i];
            lidos[projetos[i].Caminho] = new($"{i:x2}a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7f8a9", autor, agora.AddMinutes(-minutos), assunto);
        }

        return Task.FromResult<IReadOnlyDictionary<string, UltimoCommit>>(lidos);
    }
}
