using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.Core.Comandos;
using GitStation.Core.Interacao;
using GitStation.Core.Operacoes;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class ParidadeGitTests
{
    [Fact]
    public void Processos_encontra_conflito_de_stash_fora_da_busca_e_sem_merge()
    {
        using var repo = RepositorioDescartavel.Criar();
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "stash\n");
        repo.Rodar("stash", "push");
        repo.Commitar("README.md", "atual\n", "mudança local");
        Action aplicar = () => repo.Rodar("stash", "apply");
        aplicar.Should().Throw<InvalidOperationException>();
        var pasta = new PastaDeDados(Directory.CreateDirectory(Path.Combine(repo.Raiz, "dados")).FullName);
        new Armazenamento<CatalogoDeProjetos>(pasta, "projetos").Salvar(new() { Raiz = repo.Raiz }).EhOk.Should().BeTrue();

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), pasta);
            var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
            try
            {
                var grade = ((JanelaPrincipalViewModel)janela.DataContext).Grade;
                await grade.LerAsync();
                using var tempo = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                while (grade.Lendo) await Task.Delay(20, tempo.Token);
                var item = grade.Visiveis.Single(i => i.Caminho == repo.Caminho);
                // O estado usado pelo menu vem do mesmo ambiente Git isolado que criou o conflito.
                var leitor = new GitStation.Core.Estado.LeitorDeEstado(GitDeTeste.Criar());
                item.Situacao = new(await leitor.LerAsync(item.Projeto), "");
                item.RequerAtencao.Should().BeTrue();
                var menu = janela.MenuDeExemplo(item);
                ((Wpf.Ui.Controls.MenuItem)menu.Items[0]).Header.Should().Be("Resolver conflitos");
                grade.Busca = "sem-resultado";
                grade.Visiveis.Should().BeEmpty();
                var processos = new ContextMenu();
                janela.PreencherProcessos(processos);
                processos.Items.OfType<Wpf.Ui.Controls.MenuItem>().Should().Contain(i => i.Header.Equals("w · Resolver conflitos"));
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Busca_de_comandos_fica_centralizada_e_encolhe_em_janelas_estreitas()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-paleta-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<GitStation.App.Modulos.JanelaPrincipal.JanelaPrincipal>();
                try
                {
                    var faixa = (Grid)janela.FindName("FaixaDeComandos");
                    var busca = (FrameworkElement)janela.FindName("FaixaDaBuscaUnica");
                    var barra = (FrameworkElement)janela.FindName("BotaoBarra");

                    foreach (var largura in new[] { 1200, 480 })
                    {
                        faixa.Measure(new Size(largura, 40));
                        faixa.Arrange(new Rect(0, 0, largura, 40));
                        var inicio = busca.TranslatePoint(new Point(0, 0), faixa).X;
                        (inicio + (busca.ActualWidth / 2)).Should().BeApproximately(faixa.ActualWidth / 2, 1);
                        inicio.Should().BeGreaterThan(barra.ActualWidth);
                        busca.ActualWidth.Should().BeApproximately(Math.Min(724, faixa.ActualWidth - 256), 1);
                    }
                }
                finally
                {
                    janela.Close();
                }
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    [Fact]
    public void Grade_tem_menu_desde_a_criacao_e_redimensiona_as_colunas_de_dados()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var dados = Directory.CreateTempSubdirectory("gitstation-grade-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<GitStation.App.Modulos.JanelaPrincipal.JanelaPrincipal>();
                try
                {
                    var grade = (DataGrid)janela.FindName("Grade");
                    grade.ContextMenu.Should().NotBeNull();
                    grade.CanUserResizeColumns.Should().BeTrue();
                    grade.Columns.Where(c => c.Header is string).Should().OnlyContain(c => c.CanUserResize && c.MinWidth > 0);
                    grade.Columns.Take(1).Should().OnlyContain(c => !c.CanUserResize);
                    ScrollViewer.GetHorizontalScrollBarVisibility(grade).Should().Be(ScrollBarVisibility.Auto);
                    grade.Measure(new Size(1000, 400));
                    grade.Arrange(new Rect(0, 0, 1000, 400));
                    grade.UpdateLayout();
                    var cabecalho = GitStation.App.Controles.Visuais.Descendentes(grade).OfType<System.Windows.Controls.Primitives.DataGridColumnHeader>()
                        .Single(c => Equals(c.Content, "Projeto"));
                    cabecalho.ApplyTemplate();
                    cabecalho.Template.FindName("PART_RightHeaderGripper", cabecalho)
                        .Should().BeOfType<System.Windows.Controls.Primitives.Thumb>();
                }
                finally
                {
                    janela.Close();
                }
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    static ConflitoDoGit Conflito() =>
        new("Merge", new Projeto("loja-core", @"C:\x\core", []), "Conflito no merge de develop", "UU a.txt", null, "Já resolvi", "Pular este projeto", "Abortar tudo");

    [Fact]
    public void Barra_tem_pull_com_stash_como_pilula_e_Status_no_menu_Mais()
    {
        BarraDeAcoesViewModel.Definicoes.Select(d => d.Texto).Take(4).Should().Equal("Fetch", "Pull", "Pull com stash", "Checkout");
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Pull com stash").IdPrincipal.Should().Be("git.sync");
        AcoesDoProjeto.SoNeste.Should().Contain(("git.sync", "Pull com stash"));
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

            catalogo.Obter("git.amend")!.Texto.Should().Be("Amend");
            catalogo.Todos.Select(c => c.Id).Should().Contain(["git.checkout", "git.cherry-fila", "git.commit", "git.push", "projetos.gerenciar", "app.sobre"]);
            catalogo.Obter("git.historico-marcados").Should().NotBeNull();
            catalogo.Buscar("pull stash").Should().Contain(c => c.Id == "git.sync" && c.Texto.StartsWith("Pull com stash", StringComparison.Ordinal));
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

        var resposta = await new ResolvedorDeConflitosWpf(janelas, new(GitDeTeste.Criar())).DecidirAsync(Conflito());

        resposta.Should().Be(decisao);
        janelas.Abertas.Should().ContainSingle().Which.Id.Should().Be(ResolvedorDeConflitosWpf.JanelaId);
    }

    [Fact]
    public async Task Resolvedor_sem_resposta_aborta_o_caminho_seguro()
    {
        var resposta = await new ResolvedorDeConflitosWpf(new JanelasFalsas { RespostaDoDialogo = null }, new(GitDeTeste.Criar())).DecidirAsync(Conflito());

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
                using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos);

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
    public void Cherry_pick_direto_resume_commits_aplicados_mesmo_quando_o_lote_e_interrompido()
    {
        var projeto = new Projeto("core", @"C:\exemplo\core", []);
        var falha = ResultadoDoProjeto<ResultadoDeCherryPick>.Falha(new Erro("Conflito"), new(2, 1, 3));
        var resumo = new ResumoDoLote<ResultadoDeCherryPick>("Cherry-pick", [new(projeto, falha)], true);

        var texto = JanelaCherryPickViewModel.DescreverResultadoDireto(Resultado.Ok(resumo));

        texto.Should().Contain("2 commits aplicados").And.Contain("1 pulado").And.Contain("3 não executados")
            .And.Contain("1 com erro").And.Contain("interrompido");
    }

    [Fact]
    public void Cherry_pick_direto_mostra_sucesso_e_cancelamento()
    {
        var projeto = new Projeto("core", @"C:\exemplo\core", []);
        var sucesso = ResultadoDoProjeto<ResultadoDeCherryPick>.Ok(new(1, 0, 0));
        var resumo = new ResumoDoLote<ResultadoDeCherryPick>("Cherry-pick", [new(projeto, sucesso)], false);

        JanelaCherryPickViewModel.DescreverResultadoDireto(Resultado.Ok(resumo)).Should().Be("1 commit aplicado");
        JanelaCherryPickViewModel.DescreverResultadoDireto(Resultado.Falha<ResumoDoLote<ResultadoDeCherryPick>>(Erro.Cancelado))
            .Should().Be("Cherry-pick cancelado.");
    }

    [Fact]
    public void Stash_dos_commits_mostra_sucesso_e_resultado_parcial_no_rodape()
    {
        var projeto = new Projeto("core", @"C:\exemplo\core", []);
        var sucesso = ResultadoDoProjeto<ResultadoDeStashDeCommits>.Ok(new(1));
        var aviso = ResultadoDoProjeto<ResultadoDeStashDeCommits>.Aviso("commit sem pai", new(2));
        var resumo = new ResumoDoLote<ResultadoDeStashDeCommits>("Stash", [new(projeto, sucesso)], false);

        JanelaCherryPickViewModel.DescreverResultadoDoStash(Resultado.Ok(resumo)).Should().Be("1 stash criado");
        var parcial = resumo with { Itens = [new(projeto, aviso)] };
        JanelaCherryPickViewModel.DescreverResultadoDoStash(Resultado.Ok(parcial))
            .Should().Contain("2 stashes criados").And.Contain("1 com aviso");
        JanelaCherryPickViewModel.DescreverResultadoDoStash(Resultado.Falha<ResumoDoLote<ResultadoDeStashDeCommits>>(Erro.Cancelado))
            .Should().Be("Stash cancelado.");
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
                using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos);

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
                using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos);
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

    [Fact]
    public void Busca_em_todos_aplica_texto_e_branch_em_todas_as_abas_e_devolve_os_filtros_de_cada_uma()
    {
        using var core = RepositorioDescartavel.Criar();
        using var web = RepositorioDescartavel.Criar();
        core.Commitar("core.txt", "core", "busca-comum core");
        web.Commitar("web.txt", "web", "busca-comum web");
        web.Rodar("branch", "recorte");
        web.Commitar("fora.txt", "fora", "busca-comum fora do recorte");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-abas-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos);
                modelo.ConsultarProjetos([core.ComoProjeto("loja-core"), web.ComoProjeto("loja-web")]);
                modelo.PodePesquisarEmTodosProjetos.Should().BeTrue();
                var (primeiro, segundo) = (modelo.Paineis[0], modelo.Paineis[1]);
                modelo.PainelAtual = segundo;
                (modelo.Texto, modelo.Escopo) = ("Commit inicial", "recorte");
                modelo.PainelAtual = primeiro;
                modelo.Texto = "local-core";
                await modelo.CarregarAsync();
                segundo.Visao.Should().BeNull();

                // A branch digitada na aba atual vale para todos os projetos, não só para o primeiro.
                modelo.PesquisarEmTodosProjetos = true;
                modelo.Texto = "busca-comum";
                modelo.Escopo = "recorte";
                await EsperarVisaoAsync(segundo, "busca-comum web");
                await EsperarAsync(() => primeiro.Status == "Branch não encontrada");
                primeiro.Visao.Should().BeNull();
                primeiro.DescricaoDoVazio.Should().Be("Este projeto não tem a branch ou tag recorte.");
                modelo.PainelAtual = segundo;
                (modelo.Texto, modelo.Escopo).Should().Be(("busca-comum", "recorte"));

                // Desmarcar devolve a cada aba os filtros que ela tinha antes.
                modelo.PesquisarEmTodosProjetos = false;
                await EsperarVisaoAsync(segundo, "Commit inicial");
                (modelo.Texto, modelo.Escopo).Should().Be(("Commit inicial", "recorte"));
                modelo.PainelAtual = primeiro;
                (modelo.Texto, modelo.Escopo).Should().Be(("local-core", "HEAD"));
                await EsperarAsync(() => primeiro.Visao is { } visao && !visao.Cast<LinhaDeCommit>().Any());
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    static async Task EsperarVisaoAsync(PainelDeHistorico painel, string assunto) =>
        await EsperarAsync(() => painel.Visao?.Cast<LinhaDeCommit>().Select(l => l.Assunto).SequenceEqual([assunto]) == true);

    static async Task EsperarAsync(Func<bool> condicao)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!condicao()) await Task.Delay(30, prazo.Token);
    }
}
