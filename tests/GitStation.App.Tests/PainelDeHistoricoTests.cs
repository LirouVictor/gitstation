using GitStation.App.Modulos.CherryPick;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.TestKit;
using GitStation.Core.Repos;
using GitStation.Core.Armazenamento;
using GitStation.Core.Projetos;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.IO;
using System.Text;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    [Fact]
    public void Carrega_uma_visao_por_aba_e_publica_dados_novos_com_o_mesmo_filtro()
    {
        using var repo = RepositorioDescartavel.Criar();
        using var outro = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados-app")));
            var projetos = new ProjetosEmMemoria([repo.ComoProjeto(), outro.ComoProjeto("outro")]);
            projetos.Marcar(repo.Caminho, true);
            projetos.Marcar(outro.Caminho, true);
            var git = GitDeTeste.Criar();
            using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos, projetos,
                new LeitorDeHistorico(git), new LeitorDeDetalhes(git), new SugestoesDeBranches(git));
            modelo.LadoALado = false;
            var publicacoes = new int[modelo.Paineis.Count];
            for (var i = 0; i < modelo.Paineis.Count; i++)
            {
                var indice = i;
                modelo.Paineis[i].PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(PainelDeHistorico.Visao)) publicacoes[indice]++;
                };
            }

            await modelo.CarregarAsync();
            var cargaInicial = publicacoes.ToArray();
            var primeiro = modelo.Paineis[0];
            var inicial = primeiro.Visao!.Cast<LinhaDeCommit>().Single(l => l.Assunto == "Commit inicial");
            inicial.Marcado = true;
            var cargaComDigitacao = modelo.CarregarAsync();
            modelo.Texto = "inicial";
            await cargaComDigitacao;
            primeiro.Visao!.Cast<LinhaDeCommit>().Single().Marcado.Should().BeTrue();

            await Task.Run(() => repo.Commitar("novo.txt", "novo\n", "Commit inicial novo"));
            Array.Clear(publicacoes);
            await modelo.CarregarAsync();
            primeiro.Visao!.Cast<LinhaDeCommit>().Select(l => l.Assunto).Should().Equal("Commit inicial novo", "Commit inicial");
            primeiro.Visao!.Cast<LinhaDeCommit>().Single(l => l.Commit.Hash == inicial.Commit.Hash).Marcado.Should().BeTrue();
            modelo.PainelAtual = modelo.Paineis[1];
            modelo.PainelAtual.Visao!.Cast<LinhaDeCommit>().Single().Assunto.Should().Be("Commit inicial");
            cargaInicial.Concat(publicacoes).Should().Equal(1, 1, 1, 1);
        });
    }

    [Fact]
    public void Carrega_paginas_ao_rolar_e_pesquisa_fora_do_recorte()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = GitDeTeste.Criar();
            await CriarHistoricoLongoAsync(repo.Caminho, git);
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git), somenteConsulta: true);
            await painel.CarregarAsync("volume", merges: true);
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(300);
            painel.Status.Should().Contain("Role para ver commits mais antigos");
            painel.Mapa.Should().BeNull();
            await painel.CarregarMaisAsync();
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(311);

            await painel.CarregarAsync("volume", merges: true);
            painel.Filtrar(new(Texto: "fora-do-recorte"));
            await painel.CarregarAsync("volume", merges: true);
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle(l => l.Assunto == "fora-do-recorte");
            painel.Status.Should().Be("1 de 311 commits");
            painel.Selecionada = painel.Visao!.Cast<LinhaDeCommit>().Single();
            await painel.VerBranchesAsync();
            painel.Branches.Should().Contain("volume");
        });
    }

    internal static async Task CriarHistoricoLongoAsync(string repo, IGit git)
    {
        var entrada = new StringBuilder();
        for (var i = 0; i <= 310; i++)
        {
            var mensagem = i == 0 ? "fora-do-recorte" : "comum";
            entrada.Append(CultureInfo.InvariantCulture,
                $"commit refs/heads/volume\ncommitter Teste <teste@example.test> {1700000000 + i} +0000\ndata {mensagem.Length + 1}\n{mensagem}\n\n");
        }
        var criado = await git.ExecutarAsync(Git.Em(repo).Comando("fast-import").Opcao("--quiet")
            .ComEntrada(Encoding.UTF8.GetBytes(entrada.ToString())));
        criado.EhOk.Should().BeTrue();
    }

    [Fact]
    public void Reaproveita_grafo_completo_e_atualiza_linhas_ate_a_proxima_leitura()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("a.txt", "conteúdo\n", "filtro-especifico");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = GitDeTeste.Criar();
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), null!);
            await painel.CarregarAsync("HEAD", merges: true);

            var inicial = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Assunto == "Commit inicial");
            var grafo = inicial.Grafo;
            grafo.Should().NotBeNull();
            inicial.Mapa.Should().NotBeNull();
            inicial.Marcado = true;

            await painel.FiltrarAsync(new(Texto: "filtro-especifico"));
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle();
            await painel.FiltrarAsync(new(Autor: "Teste"));
            var ampla = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice);
            ampla.Grafo.Should().BeSameAs(grafo);
            ampla.Marcado.Should().BeTrue();
            ampla.Mapa.Should().BeSameAs(inicial.Mapa);

            await painel.FiltrarAsync(new());
            painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice).Grafo.Should().BeSameAs(grafo);
            await Task.Run(() => repo.Commitar("b.txt", "outro conteúdo\n", "novo commit"));
            await painel.CarregarAsync("HEAD", merges: true, atualizarBranches: true);

            var recarregada = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Commit.Hash == inicial.Commit.Hash);
            recarregada.Grafo.Should().NotBeSameAs(grafo);
            recarregada.Marcado.Should().BeTrue();
            recarregada.Mapa.Should().NotBeSameAs(inicial.Mapa);

            await painel.CarregarAsync("revisao-inexistente", merges: true);
            var erro = painel.Status;
            await painel.FiltrarAsync(new(Autor: "Teste"));
            painel.Visao.Should().BeNull();
            painel.Status.Should().Be(erro);
        });
    }

    [Fact]
    public void Projeto_sem_a_branch_pedida_diz_que_nao_tem_e_volta_ao_normal_na_proxima_leitura()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(GitDeTeste.Criar()), null!, somenteConsulta: true);

            await painel.CarregarAsync("origin/tarefa-inexistente", merges: true);
            painel.Visao.Should().BeNull();
            painel.Status.Should().Be("Branch não encontrada");
            painel.DescricaoDoVazio.Should().Be("Este projeto não tem a branch ou tag origin/tarefa-inexistente.");

            await painel.CarregarAsync("HEAD", merges: true);
            painel.Visao!.Cast<LinhaDeCommit>().Should().NotBeEmpty();
            painel.DescricaoDoVazio.Should().Be("Ajuste os filtros ou espere a leitura do histórico.");
        });
    }

    [Fact]
    public void Pesquisa_em_todos_os_projetos_le_as_abas_ocultas_quando_ha_branch_ou_filtro()
    {
        static JanelaCherryPickViewModel.FiltrosDaAba Filtros(string texto = "", string escopo = "HEAD") => new(new(texto), escopo);

        JanelaCherryPickViewModel.LerAbasOcultas(emTodos: true, Filtros(escopo: "origin/tarefa")).Should().BeTrue();
        JanelaCherryPickViewModel.LerAbasOcultas(emTodos: true, Filtros(escopo: "")).Should().BeTrue();
        JanelaCherryPickViewModel.LerAbasOcultas(emTodos: true, Filtros(texto: "TAREFA-1")).Should().BeTrue();
        JanelaCherryPickViewModel.LerAbasOcultas(emTodos: true, Filtros()).Should().BeFalse();
        JanelaCherryPickViewModel.LerAbasOcultas(emTodos: false, Filtros(escopo: "origin/tarefa")).Should().BeFalse();
    }
}
