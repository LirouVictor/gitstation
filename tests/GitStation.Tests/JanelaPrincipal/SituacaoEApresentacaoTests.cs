using GitStation.Core.Estado;

namespace GitStation.Tests.JanelaPrincipal;

public sealed class SituacaoEApresentacaoTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();

    public void Dispose() => _repo.Dispose();

    static EstadoDoProjeto Estado(Func<EstadoDoProjeto, EstadoDoProjeto>? ajuste = null) =>
        (ajuste ?? (e => e))(new EstadoDoProjeto(new Projeto("p", @"C:x")) { Branch = "feature/x", TemUpstream = true });

    [Theory]
    [InlineData("develop", TipoDeBranch.Principal)]
    [InlineData("main", TipoDeBranch.Principal)]
    [InlineData("release-1.2", TipoDeBranch.Principal)]
    [InlineData("feature/xyz", TipoDeBranch.Atividade)]
    public void Branch_principal_fica_apagada_e_a_de_atividade_em_negrito(string branch, TipoDeBranch esperado) =>
        ApresentacaoDoEstado.TipoDaBranch(Estado(e => e with { Branch = branch })).Should().Be(esperado);

    [Fact]
    public void Detached_e_falha_tem_tipo_proprio()
    {
        ApresentacaoDoEstado.TipoDaBranch(Estado(e => e with { Branch = "", Detached = true, Head = "abc123" })).Should().Be(TipoDeBranch.Detached);
        ApresentacaoDoEstado.TextoDaBranch(Estado(e => e with { Branch = "", Detached = true, Head = "abc123" })).Should().Be("detached (abc123)");
        ApresentacaoDoEstado.TipoDaBranch(Estado(e => e with { Falha = "pasta não encontrada" })).Should().Be(TipoDeBranch.Desconhecida);
    }

    [Fact]
    public void Situacao_limpa_alterada_e_com_operacao()
    {
        ApresentacaoDoEstado.Situacao(Estado()).Select(e => e.Texto).Should().Equal("limpo");
        ApresentacaoDoEstado.TemAlteracoes(Estado()).Should().BeFalse();

        var sujo = Estado(e => e with { Alteracoes = 2, NaoVersionados = 1 });
        ApresentacaoDoEstado.Situacao(sujo).Select(e => e.Texto).Should().Equal("2 alterados", "1 não versionado");
        ApresentacaoDoEstado.TemAlteracoes(sujo).Should().BeTrue();
        ApresentacaoDoEstado.Arquivos(sujo).Should().Be(3);

        var naoVersionados = Estado(e => e with { NaoVersionados = 4 });
        ApresentacaoDoEstado.TemAlteracoes(naoVersionados).Should().BeTrue();
        ApresentacaoDoEstado.Situacao(naoVersionados)[0].Tom.Should().Be(TomDaEtiqueta.Amarelo);

        var rebase = Estado(e => e with { Operacao = "rebase em andamento" });
        ApresentacaoDoEstado.TemAlteracoes(rebase).Should().BeTrue();
        ApresentacaoDoEstado.Situacao(rebase)[0].Tom.Should().Be(TomDaEtiqueta.Vermelho);
    }

    [Fact]
    public void Origin_mostra_adiante_atras_em_dia_e_sem_origin()
    {
        ApresentacaoDoEstado.Origin(Estado(e => e with { Ahead = 2, Behind = 3 })).Select(e => e.Texto).Should().Equal("↑2", "↓3");
        ApresentacaoDoEstado.Origin(Estado()).Select(e => e.Texto).Should().Equal("em dia");
        ApresentacaoDoEstado.Origin(Estado(e => e with { TemUpstream = false })).Select(e => e.Texto).Should().Equal("sem upstream");
    }

    [Fact]
    public async Task Leitor_de_situacao_traz_estado_sem_depender_de_versao_do_pom()
    {
        File.WriteAllText(Path.Combine(_repo.Caminho, "pom.xml"), "<project><artifactId>a</artifactId><version>3.4.5</version></project>");
        File.WriteAllText(Path.Combine(_repo.Caminho, "README.md"), "mudou\n");
        var git = GitDeTeste.Criar();
        var leitor = new LeitorDeSituacao(new LeitorDeEstado(git), git);

        var situacao = (await leitor.LerTodosAsync([_repo.ComoProjeto()])).Single();

        situacao.Versao.Should().BeNullOrEmpty();
        situacao.Estado.Branch.Should().Be("main");
        situacao.Estado.Alteracoes.Should().Be(1);
        situacao.Estado.NaoVersionados.Should().Be(1);
    }

    [Fact]
    public async Task Versao_anterior_so_e_reaproveitada_com_o_mesmo_head_e_fonte()
    {
        _repo.Commitar("versao.txt", "1.0\n", "Versão inicial");
        _repo.Commitar("outra.txt", "2.0\n", "Segunda fonte de versão");
        var git = GitDeTeste.Criar();
        var leitor = new LeitorDeSituacao(new LeitorDeEstado(git), git);
        var projeto = _repo.ComoProjeto() with { FonteDaVersao = new("versao.txt") };
        var anterior = (await leitor.LerTodosAsync([projeto])).Single();
        var cache = new Dictionary<string, SituacaoDoProjeto> { [projeto.Caminho] = anterior with { Versao = "cache" } };

        (await leitor.LerTodosAsync([projeto], cache)).Single().Versao.Should().Be("cache");
        var outraFonte = projeto with { FonteDaVersao = new("outra.txt") };
        (await leitor.LerTodosAsync([outraFonte], cache)).Single().Versao.Should().Be("2.0");
        _repo.Commitar("versao.txt", "3.0\n", "Nova versão");
        (await leitor.LerTodosAsync([projeto], cache)).Single().Versao.Should().Be("3.0");
    }

    [Fact]
    public async Task Catalogo_de_pasta_agrupa_por_subpasta_de_familia()
    {
        var raiz = Path.Combine(Path.GetTempPath(), "mg" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var git = GitDeTeste.Criar();
            foreach (var relativo in new[] { "solto", @"web\site", @"framework\fw1", @"pda\loja-app" })
            {
                var pasta = Path.Combine(raiz, relativo);
                Directory.CreateDirectory(pasta);
                (await git.ExecutarBrutoAsync(Git.Em(pasta).Comando("init"))).Sucesso.Should().BeTrue();
            }

            var config = new ConfiguracaoDeProjetos(new PastaDeDados(Path.Combine(raiz, "dados")));
            config.Salvar(CatalogoDePasta.Criar(raiz)).EhOk.Should().BeTrue();

            var projetos = config.Projetos.ToDictionary(p => p.Nome, p => p.Grupos);
            projetos.Should().HaveCount(4);
            projetos["solto"].Should().BeEmpty();
            projetos["site"].Should().Equal(Familias.Web);
            projetos["fw1"].Should().Equal(Familias.Framework);
            projetos["loja-app"].Should().Equal(Familias.App);
        }
        finally
        {
            foreach (var arquivo in Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories)) File.SetAttributes(arquivo, FileAttributes.Normal);
            Directory.Delete(raiz, recursive: true);
        }
    }
    [Fact]
    public void Descoberta_em_pasta_pai_inclui_repositorios_em_subpastas_sem_entrar_neles()
    {
        using var avulso = RepositorioDescartavel.Criar();
        var raiz = Path.Combine(avulso.Caminho, "projetos");
        var direto = Path.Combine(raiz, "direto");
        var agrupado = Path.Combine(raiz, "grupo", "agrupado");
        Directory.CreateDirectory(Path.Combine(direto, ".git"));
        Directory.CreateDirectory(Path.Combine(agrupado, ".git"));
        Directory.CreateDirectory(Path.Combine(direto, "submodulo"));
        File.WriteAllText(Path.Combine(direto, "submodulo", ".git"), "gitdir: outro");
        Directory.CreateDirectory(Path.Combine(raiz, "sem-git"));

        var (caminhos, avisos) = ResolvedorDeProjetos.DescobrirRepositorios(raiz);

        caminhos.Should().Equal(direto, agrupado);
        avisos.Should().BeEmpty();
    }

}
