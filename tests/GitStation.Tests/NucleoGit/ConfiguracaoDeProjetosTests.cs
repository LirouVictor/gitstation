namespace GitStation.Tests.NucleoGit;

public sealed class ConfiguracaoDeProjetosTests : IDisposable
{
    readonly string _raiz = Path.Combine(Path.GetTempPath(), "mc" + Guid.NewGuid().ToString("N")[..6]);

    public ConfiguracaoDeProjetosTests() => Directory.CreateDirectory(_raiz);

    PastaDeDados Pasta => new(Path.Combine(_raiz, "dados"));

    string ArquivoDeProjetos => Path.Combine(Pasta.Caminho, "projetos.json");

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    string Repo(params string[] partes)
    {
        var caminho = Path.Combine([_raiz, "raiz", .. partes]);
        Directory.CreateDirectory(Path.Combine(caminho, ".git"));
        return caminho;
    }

    /// <summary>Grava o catálogo padrão apontando para a raiz de teste, para nunca olhar para pastas reais.</summary>
    ConfiguracaoDeProjetos Abrir(Func<CatalogoDeProjetos, CatalogoDeProjetos>? ajustar = null)
    {
        var catalogo = CatalogoDeProjetos.Padrao() with { Raiz = Path.Combine(_raiz, "raiz") };
        new Armazenamento<CatalogoDeProjetos>(Pasta, "projetos").Salvar(ajustar?.Invoke(catalogo) ?? catalogo);
        return new ConfiguracaoDeProjetos(Pasta);
    }

    [Fact]
    public void Primeira_leitura_sem_arquivo_cria_os_quatro_grupos_no_formato_proprio()
    {
        var config = new ConfiguracaoDeProjetos(new PastaDeDados(Path.Combine(_raiz, "novo")));

        config.Catalogo.Grupos.Select(g => g.Id).Should().Equal("WEB", "FRAMEWORK", "APP", "FRAMEWORK-TC");
        File.Exists(Path.Combine(_raiz, "novo", "projetos.json")).Should().BeTrue();
    }

    [Fact]
    public void Descobre_pela_pasta_raiz_web_framework_e_pda_na_ordem_dos_grupos()
    {
        Repo("web", "b-web");
        Repo("web", "a-web");
        Directory.CreateDirectory(Path.Combine(_raiz, "raiz", "web", "sem-git"));
        Repo("framework", "framework-x");
        Repo("pda", "loja-app");
        Repo("pda", "framework-tc");
        Repo("pda", "outro");

        var config = Abrir();

        config.Projetos.Select(p => p.Nome).Should().Equal("a-web", "b-web", "framework-x", "loja-app", "outro", "framework-tc");
        config.Projetos.Select(p => p.GrupoPrincipal).Should().Equal("WEB", "WEB", "FRAMEWORK", "APP", "APP", "FRAMEWORK-TC");
        config.Projetos.Single(p => p.Nome == "framework-x").EhFramework.Should().BeTrue();
    }

    [Fact]
    public void Grupo_com_padrao_soma_vinculos_e_o_principal_persistido_vence()
    {
        Repo("web", "loja-web");
        Repo("framework", "framework-core");
        var config = Abrir();
        var novo = new GrupoDeProjetos("novo", "Cliente Á") { Cor = "#3498AB", Padroes = ["LOJA*"] };

        config.Salvar(config.Catalogo with { Grupos = [novo, .. config.Catalogo.Grupos] }).EhOk.Should().BeTrue();

        var web = config.Projetos.Single(p => p.Nome == "loja-web");
        web.Grupos.Should().BeEquivalentTo("novo", "WEB");
        web.GrupoPrincipal.Should().Be("WEB");

        var principais = new Dictionary<string, string>(config.Catalogo.Principais) { [web.Caminho] = "novo" };
        config.Salvar(config.Catalogo with { Principais = principais });
        new ConfiguracaoDeProjetos(Pasta).Projetos.Single(p => p.Nome == "loja-web").GrupoPrincipal.Should().Be("novo");
    }

    [Fact]
    public void Agrupar_repositorios_ja_cadastrados_cria_grupo_e_preserva_vinculos_anteriores()
    {
        var core = Repo("web", "core");
        var util = Repo("avulso", "util");
        var config = Abrir(c => c with { Repositorios = [core, util] });
        var atualizado = config.Catalogo.AdicionarAoGrupo(" Equipe ", [core, util, core]);
        var grupo = atualizado.Grupos.Single(g => g.Nome == "Equipe");
        atualizado = atualizado.AdicionarAoGrupo("equipe", [util]);

        config.Salvar(atualizado).EhOk.Should().BeTrue();
        var reaberto = new ConfiguracaoDeProjetos(Pasta);
        reaberto.Catalogo.Grupos.Should().ContainSingle(g => g.Id == grupo.Id).Which.Projetos.Should().Equal(core, util);
        reaberto.Catalogo.Repositorios.Should().Equal(core, util);
        reaberto.Projetos.Single(p => p.Caminho == core).Grupos.Should().Contain(["WEB", grupo.Id]);
        reaberto.Projetos.Single(p => p.Caminho == util).Grupos.Should().Equal(grupo.Id);
    }

    [Fact]
    public void Fonte_da_versao_pode_ser_aplicada_a_varios_projetos_no_mesmo_salvamento()
    {
        var projetos = new[] { Repo("avulso", "a"), Repo("avulso", "b"), Repo("avulso", "c") };
        var config = Abrir(c => c with { Repositorios = projetos });
        var fonte = new FonteDaVersao("pom.xml", "version");
        config.Salvar(config.Catalogo.DefinirFontesDaVersao(projetos.Take(2), fonte)).EhOk.Should().BeTrue();

        var reaberto = new ConfiguracaoDeProjetos(Pasta);
        reaberto.Projetos.Where(p => p.FonteDaVersao == fonte).Select(p => p.Caminho).Should().BeEquivalentTo(projetos.Take(2));
        reaberto.Projetos.Single(p => p.Caminho == projetos[2]).FonteDaVersao.Should().BeNull();
    }

    [Fact]
    public void Fonte_da_versao_e_salva_por_projeto_e_pode_ser_removida()
    {
        var core = Repo("avulso", "core");
        var web = Repo("avulso", "web");
        var config = Abrir(c => c with { Repositorios = [core, web] });
        var fonte = new FonteDaVersao("pom.xml", "version");
        config.Salvar(config.Catalogo.DefinirFonteDaVersao(core, fonte)).EhOk.Should().BeTrue();
        var reaberto = new ConfiguracaoDeProjetos(Pasta);
        reaberto.Projetos.Single(p => p.Caminho == core).FonteDaVersao.Should().Be(fonte);
        reaberto.Projetos.Single(p => p.Caminho == web).FonteDaVersao.Should().BeNull();
        reaberto.Salvar(reaberto.Catalogo.DefinirFonteDaVersao(core, null)).EhOk.Should().BeTrue();
        new ConfiguracaoDeProjetos(Pasta).Projetos.Should().OnlyContain(p => p.FonteDaVersao == null);
    }

    [Fact]
    public void Editar_grupo_preserva_id_e_excluir_preserva_repositorio_que_so_estava_no_grupo()
    {
        var a = Repo("manual", "a");
        var b = Repo("manual", "b");
        var grupo = new GrupoDeProjetos("equipe", "Equipe") { Projetos = [a] };
        var config = Abrir(c => c with { Grupos = [grupo], Repositorios = [b] });

        config.Salvar(config.Catalogo.EditarGrupo(grupo.Id, " Renomeado ", config.Projetos, [b])).EhOk.Should().BeTrue();
        config.Catalogo.Obter(grupo.Id)!.Nome.Should().Be("Renomeado");
        config.Projetos.Single(p => p.Caminho == a).Grupos.Should().BeEmpty();
        config.Projetos.Single(p => p.Caminho == b).Grupos.Should().Equal(grupo.Id);

        config.Salvar(config.Catalogo.ExcluirGrupo(grupo.Id)).EhOk.Should().BeTrue();
        new ConfiguracaoDeProjetos(Pasta).Projetos.Select(p => p.Caminho).Should().BeEquivalentTo([a, b]);
    }

    [Fact]
    public void Desmarcar_membro_automatico_preserva_regra_e_permite_adicionar_de_novo()
    {
        var core = Repo("framework", "framework-core");
        var config = Abrir();
        var grupo = config.Catalogo.Obter(Familias.Framework)!;
        config.Projetos.Single(p => p.Caminho == core).Grupos.Should().Contain(grupo.Id);

        config.Salvar(config.Catalogo.EditarGrupo(grupo.Id, grupo.Nome, config.Projetos, [])).EhOk.Should().BeTrue();
        config.Projetos.Single(p => p.Caminho == core).Grupos.Should().BeEmpty();
        config.Catalogo.Obter(grupo.Id)!.DescobertaAutomatica.Should().BeTrue();

        config.Salvar(config.Catalogo.AdicionarAoGrupo(grupo.Nome, [core])).EhOk.Should().BeTrue();
        config.Projetos.Single(p => p.Caminho == core).Grupos.Should().Contain(grupo.Id);
    }

    [Fact]
    public void Renomear_grupo_preserva_a_familia_tecnica()
    {
        Repo("framework", "framework-core");
        var config = Abrir();

        config.Salvar(config.Catalogo with
        {
            Grupos = [.. config.Catalogo.Grupos.Select(g => g.Id == "FRAMEWORK" ? g with { Nome = "Bibliotecas" } : g)],
        });

        var projeto = new ConfiguracaoDeProjetos(Pasta).Projetos.Single();
        projeto.Familia.Should().Be(Familias.Framework);
        config.Catalogo.NomeDoGrupo("FRAMEWORK").Should().Be("Bibliotecas");
    }

    [Fact]
    public void Excluir_grupos_preserva_os_repositorios_como_sem_grupo()
    {
        Repo("web", "loja-web");
        var config = Abrir();

        config.Salvar(config.Catalogo with { Grupos = [] });

        var projeto = config.Projetos.Single();
        projeto.Grupos.Should().BeEmpty();
        projeto.GrupoPrincipal.Should().Be(GruposEspeciais.SemGrupo);
        new ProjetosConfigurados(config).DoGrupo(GruposEspeciais.SemGrupo).Should().ContainSingle();
    }

    [Fact]
    public void Busca_recursiva_inclui_aninhados_e_marcador_git_em_arquivo_sem_duplicar_raizes()
    {
        var pai = Path.Combine(_raiz, "aninhados");
        var filho = Path.Combine(pai, "modulos", "filho");
        var neto = Path.Combine(filho, "neto");
        foreach (var d in new[] { pai, filho, neto }) Directory.CreateDirectory(Path.Combine(d, ".git"));
        Directory.CreateDirectory(Path.Combine(pai, ".git", "interno", ".git"));
        var worktree = Path.Combine(pai, "worktree");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: x");

        var config = Abrir(c => c with { PastasDeBusca = [pai, filho] });

        config.Projetos.Select(p => p.Caminho).Should().BeEquivalentTo([pai, filho, neto, worktree]);
    }

    [Fact]
    public void Repositorio_adicional_e_incluido_uma_vez()
    {
        var avulso = Repo("avulso", "meu");

        Abrir(c => c with { Repositorios = [avulso, avulso] }).Projetos.Should().ContainSingle(p => p.Caminho == avulso);
    }

    [Theory]
    [InlineData("FRAMEWORK-X", "framework-?", true)]
    [InlineData("framework-xx", "framework-?", false)]
    [InlineData("Loja-web", "loja*", true)]
    public void Curingas_sem_diferenciar_caixa(string nome, string padrao, bool casa) =>
        ResolvedorDeProjetos.Casa(nome, padrao).Should().Be(casa);

    [Fact]
    public void Validacao_rejeita_cor_invalida_nome_repetido_e_caminho_relativo()
    {
        var ok = new GrupoDeProjetos("a", "A");
        new CatalogoDeProjetos { Grupos = [ok with { Cor = "cor inválida" }] }.Validar().Should().NotBeNull();
        new CatalogoDeProjetos { Grupos = [ok, ok with { Id = "b" }] }.Validar().Should().NotBeNull();
        new CatalogoDeProjetos { Grupos = [ok with { Id = "TODOS" }] }.Validar().Should().NotBeNull();
        new CatalogoDeProjetos { Repositorios = ["relativo"] }.Validar().Should().NotBeNull();
        new CatalogoDeProjetos { Grupos = [ok with { Cor = "#aabbcc" }] }.Validar().Should().BeNull();
    }

    [Fact]
    public void Arquivo_invalido_usa_o_backup_e_nunca_e_sobrescrito()
    {
        var config = Abrir();
        config.Salvar(config.Catalogo with { Grupos = [new GrupoDeProjetos("so", "Só este")] });
        config.Salvar(config.Catalogo with { Grupos = [new GrupoDeProjetos("so", "Só este"), new GrupoDeProjetos("dois", "Dois")] });
        File.WriteAllText(ArquivoDeProjetos, "invalido");

        var recuperada = new ConfiguracaoDeProjetos(Pasta);

        recuperada.Aviso.Should().Contain("Original preservado");
        recuperada.Catalogo.Grupos.Should().NotBeEmpty();
        File.ReadAllText(ArquivoDeProjetos).Should().Be("invalido");
    }

    [Fact]
    public void Modo_beta_e_gravado_e_lido_de_novo()
    {
        var config = Abrir();
        config.Ligado.Should().BeFalse();

        config.SalvarModoBeta(true).EhOk.Should().BeTrue();

        new ConfiguracaoDeProjetos(Pasta).Ligado.Should().BeTrue();
    }

    [Fact]
    public void Trocar_a_raiz_procura_de_novo_os_projetos_reconhecidos_e_mantem_os_demais()
    {
        var antiga = Repo("web", "loja-web");
        var config = Abrir(c => c with { Grupos = [.. c.Grupos.Select(g => g.Id == "WEB" ? g with { Projetos = [antiga, "meu-projeto"] } : g)] });

        var novaRaiz = Path.Combine(_raiz, "nova");
        var nova = Path.Combine(novaRaiz, "qualquer", "loja-web");
        Directory.CreateDirectory(Path.Combine(nova, ".git"));

        config.SalvarRaiz(novaRaiz).EhOk.Should().BeTrue();

        var projetosDoWeb = config.Catalogo.Obter("WEB")!.Projetos;
        projetosDoWeb.Should().Contain([nova, "meu-projeto"]).And.NotContain(antiga);
    }

    [Fact]
    public void Marcar_grupo_marca_so_os_projetos_dele()
    {
        Repo("web", "loja-web");
        Repo("framework", "framework-core");
        var projetos = new ProjetosConfigurados(Abrir());

        projetos.MarcarGrupo("WEB", true);

        projetos.Marcados.Select(p => p.Nome).Should().Equal("loja-web");
        projetos.Grupos.Should().Contain("WEB");
    }
}
