using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.Historico;
using GitStation.TestKit;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using System.Globalization;
using System.Text;

namespace GitStation.App.Tests;

public sealed class PainelDeHistoricoTests
{
    [Fact]
    public void Mostra_recorte_antes_da_leitura_completa_e_reaplica_o_filtro()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitComHistoricoPausado(GitDeTeste.Criar());
            var entrada = new StringBuilder();
            for (var i = 0; i <= 310; i++)
            {
                var mensagem = i == 0 ? "fora-do-recorte" : "comum";
                entrada.Append(CultureInfo.InvariantCulture,
                    $"commit refs/heads/volume\ncommitter Teste <teste@example.test> {1700000000 + i} +0000\ndata {mensagem.Length + 1}\n{mensagem}\n\n");
            }
            var criado = await git.ExecutarAsync(Git.Em(repo.Caminho).Comando("fast-import").Opcao("--quiet")
                .ComEntrada(Encoding.UTF8.GetBytes(entrada.ToString())));
            criado.EhOk.Should().BeTrue();
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), null!, somenteConsulta: true);
            var carregando = painel.CarregarAsync("volume", merges: true);
            try
            {
                await git.ChegouNaLeituraCompleta.Task.WaitAsync(TimeSpan.FromSeconds(15));
                painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(300);
                painel.Status.Should().Contain("recorte inicial");
                painel.Filtrar(new(Texto: "fora-do-recorte"));
                painel.Visao!.Cast<LinhaDeCommit>().Should().BeEmpty();
            }
            finally
            {
                git.LiberarLeituraCompleta.TrySetResult();
                await carregando;
            }
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle(l => l.Assunto == "fora-do-recorte");
            painel.Status.Should().Be("1 de 311 commits");
        });
    }

    sealed class GitComHistoricoPausado(IGit interno) : IGit
    {
        public TaskCompletionSource ChegouNaLeituraCompleta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LiberarLeituraCompleta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            interno.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos[0] == "log" && !args.Argumentos.Contains("--max-count"))
            {
                ChegouNaLeituraCompleta.TrySetResult();
                await LiberarLeituraCompleta.Task.WaitAsync(cancelar);
            }
            return await interno.ExecutarAsync(args, cancelar);
        }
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

            painel.Filtrar(new(Texto: "filtro-especifico"));
            painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle();
            painel.Filtrar(new(Autor: "Teste"));
            var ampla = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice);
            ampla.Grafo.Should().BeSameAs(grafo);
            ampla.Marcado.Should().BeTrue();
            ampla.Mapa.Should().BeSameAs(inicial.Mapa);

            painel.Filtrar(new());
            painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Indice == inicial.Indice).Grafo.Should().BeSameAs(grafo);
            await Task.Run(() => repo.Commitar("b.txt", "outro conteúdo\n", "novo commit"));
            await painel.CarregarAsync("HEAD", merges: true, atualizarBranches: true);

            var recarregada = painel.Visao!.Cast<LinhaDeCommit>().Single(l => l.Commit.Hash == inicial.Commit.Hash);
            recarregada.Grafo.Should().NotBeSameAs(grafo);
            recarregada.Marcado.Should().BeTrue();
            recarregada.Mapa.Should().NotBeSameAs(inicial.Mapa);

            await painel.CarregarAsync("revisao-inexistente", merges: true);
            var erro = painel.Status;
            painel.Filtrar(new(Autor: "Teste"));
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
