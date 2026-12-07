using GitStation.Core.Configuracoes;
using GitStation.Core.Operacoes.Checkout;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class AlinhamentoDeCheckoutTests : NucleoGitBase
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Checkout_alinha_tag_apos_confirmar_mas_preserva_destino_sujo_ou_sem_tag(bool sujo, bool temTag)
    {
        using var framework = RepositorioDescartavel.Criar();
        var destino = framework.ComoProjeto("dependencia") with { Grupos = ["dependencias"] };
        Projetos.Adicionar(destino);

        var commitDaTag = framework.Rodar("rev-parse", "HEAD");
        if (temTag) framework.Rodar("tag", "5.055-1");
        framework.Commitar("depois.txt", "versão mais nova\n", "depois da tag");
        var antes = framework.Rodar("rev-parse", "HEAD");
        if (sujo) File.WriteAllText(Path.Combine(framework.Caminho, "rascunho.txt"), "local");

        Repo.Rodar("checkout", "-b", "feature/alvo");
        Repo.Commitar("pom.xml", """
            <project xmlns="http://maven.apache.org/POM/4.0.0"><properties><framework.version>5.055-1</framework.version></properties></project>
            """, "informa a versão");
        Repo.Rodar("checkout", "main");
        var configuracoes = new ServicoDeConfiguracoes(new PastaDeDados(Path.Combine(Repo.Raiz, "configuracao-do-teste")));
        configuracoes.Salvar(new ConfiguracoesGerais
        {
            RegraDeCheckout = new RegraDeCheckout
            {
                Ligada = true,
                Origens = [Projeto.Nome],
                Propriedade = "properties/framework.version",
                GrupoDestino = "dependencias",
            },
        }).EhOk.Should().BeTrue();

        var alinhamento = new AlinhamentoDeCheckout(configuracoes, Projetos, GitExec, Consultas, Dialogos);
        var checkout = new CheckoutEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas,
            new AutoStash(GitExec, Consultas), alinhamento);
        var resultado = await checkout.ExecutarAsync(new OpcoesDeCheckout("feature/alvo"));

        resultado.EhOk.Should().BeTrue(resultado.ToString());
        Repo.Rodar("branch", "--show-current").Should().Be("feature/alvo");

        if (sujo || !temTag)
        {
            Dialogos.Previas.Should().BeEmpty();
            framework.Rodar("rev-parse", "HEAD").Should().Be(antes);
            resultado.Valor.Observacoes.Should().ContainSingle();
        }
        else
        {
            Dialogos.Previas.Should().ContainSingle().Which.Mensagem.Should().Contain("5.055-1");
            framework.Rodar("rev-parse", "HEAD").Should().Be(commitDaTag);
            framework.Rodar("branch", "--show-current").Should().BeEmpty();
            framework.Rodar("branch", "--list", "*_b").Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tag_do_destino_que_diverge_do_origin_pergunta_qual_usar_antes_de_alinhar(bool usarDoOrigin)
    {
        using var framework = RepositorioDescartavel.Criar();
        Projetos.Adicionar(framework.ComoProjeto("dependencia") with { Grupos = ["dependencias"] });
        var local = framework.Rodar("rev-parse", "HEAD");
        framework.Rodar("tag", "5.055-1");
        framework.Rodar("push", "origin", "5.055-1");
        framework.Commitar("movida.txt", "nova\n", "tag movida no origin");
        var doOrigin = framework.Rodar("rev-parse", "HEAD");
        framework.Rodar("push", "-f", "origin", "HEAD:refs/tags/5.055-1");
        framework.Rodar("reset", "--hard", local);

        Repo.Rodar("checkout", "-b", "feature/alvo");
        Repo.Commitar("pom.xml", "<project><properties><framework.version>5.055-1</framework.version></properties></project>", "informa a versão");
        Repo.Rodar("checkout", "main");
        var configuracoes = new ServicoDeConfiguracoes(new PastaDeDados(Path.Combine(Repo.Raiz, "configuracao-do-teste")));
        configuracoes.Salvar(new ConfiguracoesGerais
        {
            RegraDeCheckout = new RegraDeCheckout { Ligada = true, Origens = [Projeto.Nome], Propriedade = "properties/framework.version", GrupoDestino = "dependencias" },
        }).EhOk.Should().BeTrue();
        // A primeira pergunta é a da tag; a segunda, a do alinhamento (sempre sim).
        Dialogos.AoConfirmar = p => Dialogos.RespostaDaConfirmacao = Dialogos.Previas.Count > 1 || usarDoOrigin;

        var checkout = new CheckoutEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas,
            new AutoStash(GitExec, Consultas), new AlinhamentoDeCheckout(configuracoes, Projetos, GitExec, Consultas, Dialogos));
        (await checkout.ExecutarAsync(new OpcoesDeCheckout("feature/alvo"))).EhOk.Should().BeTrue();

        Dialogos.Previas.Should().HaveCount(2);
        Dialogos.Previas[0].Titulo.Should().Contain("5.055-1");
        framework.Rodar("rev-parse", "HEAD").Should().Be(usarDoOrigin ? doOrigin : local, "nunca vai em silêncio para o commit antigo");
        framework.Rodar("rev-parse", "5.055-1^{commit}").Should().Be(usarDoOrigin ? doOrigin : local);
    }

    [Fact]
    public async Task Versoes_divergentes_sao_informadas_sem_solicitar_checkout()
    {
        using var outro = RepositorioDescartavel.Criar();
        var segundo = outro.ComoProjeto("segundo");
        Repo.Commitar("pom.xml", "<project><properties><version>1.0</version></properties></project>", "primeira versão");
        outro.Commitar("pom.xml", "<project><properties><version>2.0</version></properties></project>", "segunda versão");
        var configuracoes = new ServicoDeConfiguracoes(new PastaDeDados(Path.Combine(Repo.Raiz, "configuracao-do-teste")));
        configuracoes.Salvar(new ConfiguracoesGerais
        {
            RegraDeCheckout = new RegraDeCheckout { Ligada = true, Origens = [Projeto.Nome, segundo.Nome], GrupoDestino = "dependencias" },
        }).EhOk.Should().BeTrue();

        var alinhamento = new AlinhamentoDeCheckout(configuracoes, Projetos, GitExec, Consultas, Dialogos);
        var troca = ResultadoDoProjeto<ResultadoDeCheckout>.Ok(new(true), "checkout");
        var conclusao = await alinhamento.AplicarAsync([new(Projeto, troca), new(segundo, troca)], false, CancellationToken.None);

        conclusao.Observacoes.Should().ContainSingle().Which.Texto.Should().Contain("1.0").And.Contain("2.0");
        conclusao.Itens.Should().BeEmpty();
        Dialogos.Previas.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Com_duas_regras_so_o_destino_da_origem_trocada_e_alinhado(bool destinoIndividual)
    {
        using var web = RepositorioDescartavel.Criar();
        using var app = RepositorioDescartavel.Criar();
        var frameworkWeb = web.ComoProjeto("framework-web") with { Grupos = ["framework-web"] };
        var frameworkApp = app.ComoProjeto(destinoIndividual ? "framework-web" : "framework-app") with
        {
            Grupos = destinoIndividual ? ["framework-app", "framework-web"] : ["framework-app"],
        };
        Projetos.Adicionar(frameworkWeb);
        Projetos.Adicionar(frameworkApp);
        foreach (var repo in new[] { web, app }) repo.Rodar("tag", "5.060");
        web.Commitar("depois.txt", "depois da tag\n", "depois da tag");
        app.Commitar("depois.txt", "depois da tag\n", "depois da tag");
        var antesDoApp = app.Rodar("rev-parse", "HEAD");
        Repo.Commitar("pom.xml", "<project><properties><version>5.060</version></properties></project>", "versão");

        var configuracoes = new ServicoDeConfiguracoes(new PastaDeDados(Path.Combine(Repo.Raiz, "configuracao-do-teste")));
        configuracoes.Salvar(new ConfiguracoesGerais
        {
            RegraDeCheckout = RegraDeCheckout.Com(true,
            [
                new AlinhamentoDeGrupo
                {
                    Nome = "Web", Origens = [Projeto.Nome],
                    GrupoDestino = destinoIndividual ? "" : "framework-web",
                    ProjetoDestino = destinoIndividual ? frameworkWeb.Caminho : "",
                },
                new AlinhamentoDeGrupo { Nome = "App", Origens = ["loja-app"], GrupoDestino = "framework-app" },
            ]),
        }).EhOk.Should().BeTrue();

        var alinhamento = new AlinhamentoDeCheckout(configuracoes, Projetos, GitExec, Consultas, Dialogos);
        var troca = ResultadoDoProjeto<ResultadoDeCheckout>.Ok(new(true), "checkout");
        var conclusao = await alinhamento.AplicarAsync([new(Projeto, troca)], false, CancellationToken.None);

        conclusao.Itens.Should().ContainSingle().Which.Projeto.Caminho.Should().Be(frameworkWeb.Caminho);
        Dialogos.Previas.Should().ContainSingle().Which.Titulo.Should().Contain("Web");
        web.Rodar("branch", "--show-current").Should().BeEmpty("o framework web foi para a tag em detached HEAD");
        app.Rodar("rev-parse", "HEAD").Should().Be(antesDoApp, "o grupo do app não é da regra disparada");
    }
}
