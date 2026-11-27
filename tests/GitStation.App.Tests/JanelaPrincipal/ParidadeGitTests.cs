using System.IO;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class ParidadeGitTests
{
    static ConflitoDoGit Conflito() =>
        new("Merge", new Projeto("loja-core", @"C:\x\core", []), "Conflito ao mesclar develop", "UU a.txt", null, "Já resolvi", "Pular este projeto", "Abortar tudo");

    [Fact]
    public void Barra_tem_Sync_como_pilula_e_Status_no_menu_Mais()
    {
        BarraDeAcoesViewModel.Definicoes.Select(d => d.Texto).Take(4).Should().Equal("Fetch", "Pull", "Sync", "Checkout");
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Stash").IdsDoMenu.Should().NotContain("git.sync");
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Stash").IdsDoMenu.Should().Contain("git.stash-apply");
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Mais").IdsDoMenu.Should().Contain("git.status");
    }

    [Fact]
    public async Task Abertura_do_GitStation_registra_as_acoes_Git_sem_integracoes_antigas()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-teste-");
        try
        {
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
            var catalogo = servicos.GetRequiredService<ICatalogoDeComandos>();
            var projetos = servicos.GetRequiredService<IConfiguracaoDeProjetos>();

            catalogo.Todos.Select(c => c.Id).Should().Contain(["git.checkout", "git.cherry-fila", "git.commit", "git.push", "projetos.gerenciar", "app.sobre"]);
            catalogo.Obter("git.historico-marcados").Should().NotBeNull();
            catalogo.Todos.Select(c => c.Id).Should().NotContain(["beta.gerar", "beta-auto.painel", "git.commit-pom", "mais.historico", "config.importar"]);
            projetos.Catalogo.Raiz.Should().BeEmpty();
            projetos.Projetos.Should().BeEmpty();
            (await servicos.GetRequiredService<IAmbienteSsh>().ObterAsync()).Should().BeEmpty();
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(DecisaoDeConflito.Continuar)]
    [InlineData(DecisaoDeConflito.Pular)]
    [InlineData(DecisaoDeConflito.Abortar)]
    public async Task Resolvedor_devolve_a_decisao_da_janela(DecisaoDeConflito decisao)
    {
        var janelas = new JanelasFalsas { RespostaDoDialogo = decisao };

        var resposta = await new ResolvedorDeConflitosWpf(janelas).DecidirAsync(Conflito());

        resposta.Should().Be(decisao);
        janelas.Abertas.Should().ContainSingle().Which.Id.Should().Be(ResolvedorDeConflitosWpf.JanelaId);
    }

    [Fact]
    public async Task Resolvedor_sem_resposta_aborta_o_caminho_seguro()
    {
        var resposta = await new ResolvedorDeConflitosWpf(new JanelasFalsas { RespostaDoDialogo = null }).DecidirAsync(Conflito());

        resposta.Should().Be(DecisaoDeConflito.Abortar);
    }

    [Fact]
    public void Consulta_abre_um_projeto_sem_alterar_a_selecao_do_dashboard()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-historico-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var projetos = servicos.GetRequiredService<IProjetos>();
                var projeto = new Projeto("consulta", dados.FullName, []);
                using var modelo = servicos.GetRequiredService<GitStation.App.Modulos.CherryPick.JanelaCherryPickViewModel>();

                modelo.ConsultarProjeto(projeto);

                modelo.Paineis.Should().ContainSingle().Which.Projeto.Should().Be(projeto);
                modelo.Escopo.Should().Be("HEAD");
                projetos.Marcados.Should().BeEmpty();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Cherry_pick_abre_em_todas_as_branches_sem_merges()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-cherry-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                using var modelo = servicos.GetRequiredService<GitStation.App.Modulos.CherryPick.JanelaCherryPickViewModel>();

                (modelo.Escopo, modelo.MostrarMerges).Should().Be(("", false));
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Historico_dos_marcados_abre_em_abas_e_preserva_filtros_por_projeto()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-abas-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                using var modelo = servicos.GetRequiredService<GitStation.App.Modulos.CherryPick.JanelaCherryPickViewModel>();
                modelo.ConsultarProjetos([new("core", dados.FullName, []), new("web", Path.Combine(dados.FullName, "web"), [])]);
                modelo.AbasVisiveis.Should().BeTrue();
                modelo.Paineis.Select(p => p.Visivel).Should().Equal(true, false);
                modelo.Paineis.Should().OnlyContain(p => p.SomenteConsulta);

                (modelo.Texto, modelo.Escopo, modelo.MostrarMerges) = ("erro", "develop", false);
                modelo.PainelAtual = modelo.Paineis[1];
                (modelo.Texto, modelo.Escopo, modelo.MostrarMerges).Should().Be(("", "HEAD", true));
                modelo.PainelAtual = modelo.Paineis[0];
                (modelo.Texto, modelo.Escopo, modelo.MostrarMerges).Should().Be(("erro", "develop", false));

                modelo.AlternarLayout();
                modelo.Paineis.Should().OnlyContain(p => p.Visivel);
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

}
