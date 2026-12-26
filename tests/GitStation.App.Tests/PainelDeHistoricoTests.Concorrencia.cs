using System.Collections.Concurrent;
using System.IO;
using System.Threading.Channels;
using System.Windows.Threading;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    static readonly TimeSpan PrazoDaCarga = TimeSpan.FromSeconds(10);

    [Fact]
    public void Aba_selecionada_fura_a_fila_e_falha_de_outro_projeto_libera_a_vaga()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            modelo.PainelAtual = paineis[2];
            var carga = modelo.CarregarAsync();
            var primeiros = new[] { await git.ProximoAsync(), await git.ProximoAsync() };
            primeiros.Should().BeEquivalentTo([paineis[2].Projeto.Caminho, paineis[0].Projeto.Caminho]);

            modelo.PainelAtual = paineis[4];
            git.Falhar(paineis[0].Projeto.Caminho);
            (await git.ProximoAsync()).Should().Be(paineis[4].Projeto.Caminho);
            git.LiberarTodos();
            await carga.WaitAsync(PrazoDaCarga);

            paineis[0].Visao.Should().BeNull();
            paineis[0].Status.Should().Be("Falha sintética no histórico");
            foreach (var painel in paineis.Skip(1))
                painel.Visao!.Cast<LinhaDeCommit>().Should().NotBeEmpty();
            modelo.LadoALado = true;
            paineis[2].Visao!.Cast<LinhaDeCommit>().First().Marcado = true;
            paineis[4].Visao!.Cast<LinhaDeCommit>().First().Marcado = true;
            modelo.TotalMarcados.Should().Be(2);
            await modelo.AdicionarAFilaAsync().WaitAsync(PrazoDaCarga);
            await Dispatcher.Yield(DispatcherPriority.Background);
            modelo.NaFila.Should().Be(2);
            modelo.TotalMarcados.Should().Be(0);
        });
    }

    [Fact]
    public void Pesquisa_global_publica_o_filtro_atual_ate_nos_paineis_ocultos()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            modelo.ConsultarProjetos([.. modelo.Paineis.Select(p => p.Projeto)]);
            modelo.PesquisarEmTodosProjetos = true;
            modelo.Texto = "inexistente";
            var carga = modelo.CarregarAsync();
            await git.ProximoAsync();
            await git.ProximoAsync();

            modelo.Texto = "inicial";
            modelo.PainelAtual = modelo.Paineis[^1];
            git.LiberarTodos();
            await carga.WaitAsync(PrazoDaCarga);

            git.Lidos.Should().Be(5);
            foreach (var painel in modelo.Paineis)
                painel.Visao!.Cast<LinhaDeCommit>().Should().ContainSingle(linha => linha.Assunto == "Commit inicial");
        });
    }

    [Fact]
    public void Rolagem_ignora_publicacao_em_curso_e_carrega_pagina_ao_terminar()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            git.LiberarTodos();
            modelo.ConsultarProjetos([modelo.Paineis[0].Projeto]);
            modelo.Escopo = "volume";
            var painel = modelo.PainelAtual!;
            Task? durantePublicacao = null;
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PainelDeHistorico.Visao))
                    durantePublicacao ??= modelo.CarregarMaisAsync(painel);
            };
            await modelo.CarregarAsync().WaitAsync(PrazoDaCarga);
            durantePublicacao!.IsCompletedSuccessfully.Should().BeTrue();
            git.Lidos.Should().Be(1);
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(300);

            await modelo.CarregarMaisAsync(painel).WaitAsync(PrazoDaCarga);
            git.Lidos.Should().Be(2);
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(311);
        }, repo => CriarHistoricoLongoAsync(repo.Caminho, GitDeTeste.Criar()).GetAwaiter().GetResult());
    }

    [Fact]
    public void Recarga_forcada_cancela_o_mapa_antigo_sem_prender_a_vaga()
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado(respeitaCancelamento: true);
        var hash = repo.Rodar("rev-parse", "HEAD");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados-app")));
            var projetos = new ProjetosEmMemoria([repo.ComoProjeto()]);
            projetos.Marcar(repo.Caminho, true);
            using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos, projetos,
                new LeitorDeHistorico(git), new LeitorDeDetalhes(git), new SugestoesDeBranches(git));
            var primeira = modelo.CarregarAsync();
            var mapaAntigo = await git.ProximaLeituraAsync();
            var recarga = modelo.CarregarAsync();
            await mapaAntigo.Cancelada.Task.WaitAsync(PrazoDaCarga);
            var mapaNovo = await git.ProximaLeituraAsync();
            mapaNovo.Responder(hash, "nova");
            await Task.WhenAll(primeira, recarga).WaitAsync(PrazoDaCarga);
            modelo.PainelAtual!.Mapa!.De(hash).Should().Equal("nova");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fechar_ou_substituir_a_consulta_cancela_historicos_que_aguardam_vaga(bool fechar)
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            modelo.ConsultarProjetos([.. paineis.Select(p => p.Projeto)]);
            modelo.PesquisarEmTodosProjetos = true;
            modelo.Texto = "inicial";
            var carga = modelo.CarregarAsync();
            await git.ProximoAsync();
            await git.ProximoAsync();

            if (fechar) modelo.Dispose();
            else modelo.ConsultarProjetos([paineis[4].Projeto]);
            await carga.WaitAsync(PrazoDaCarga);

            git.Lidos.Should().Be(2);
            git.Cancelados.Should().Be(2);
            if (!fechar)
            {
                git.LiberarTodos();
                await modelo.CarregarAsync().WaitAsync(PrazoDaCarga);
                modelo.PainelAtual!.Visao.Should().NotBeNull();
            }
        });
    }

    static void ComCargaControlada(Func<JanelaCherryPickViewModel, GitComCargaControlada, Task> testar,
        Action<RepositorioDescartavel>? preparar = null, int paineis = 5) =>
        ComCargaControlada((modelo, git, _) => testar(modelo, git), preparar, paineis);

    static void ComCargaControlada(Func<JanelaCherryPickViewModel, GitComCargaControlada, IServiceProvider, Task> testar,
        Action<RepositorioDescartavel>? preparar = null, int paineis = 5)
    {
        using var repo = RepositorioDescartavel.Criar();
        preparar?.Invoke(repo);
        var nomes = Enumerable.Range(0, paineis).Select(i => repo.ComoProjeto($"projeto-{i}") with
        {
            Caminho = Path.Combine(repo.Raiz, $"painel-{i}"),
        }).ToArray();
        foreach (var projeto in nomes) Directory.CreateDirectory(projeto.Caminho);
        var projetos = new ProjetosEmMemoria(nomes);
        foreach (var projeto in nomes) projetos.Marcar(projeto.Caminho, true);
        var git = new GitComCargaControlada(repo.Caminho);
        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados-app")));
            using var modelo = ActivatorUtilities.CreateInstance<JanelaCherryPickViewModel>(servicos, projetos,
                new LeitorDeHistorico(git), new LeitorDeDetalhes(git), new SugestoesDeBranches(git));
            modelo.LadoALado = false;
            try { await testar(modelo, git, servicos); }
            finally { git.LiberarTodos(); }
        });
    }

    sealed class GitComCargaControlada(string caminho) : IGit
    {
        readonly GitExecutor _git = GitDeTeste.Criar();
        readonly Channel<string> _iniciados = Channel.CreateUnbounded<string>();
        readonly ConcurrentDictionary<string, TaskCompletionSource<bool>> _portas = new();
        readonly TaskCompletionSource _liberar = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int _lidos;
        int _cancelados;

        public int Lidos => Volatile.Read(ref _lidos);
        public int Cancelados => Volatile.Read(ref _cancelados);
        public Task<string> ProximoAsync() => _iniciados.Reader.ReadAsync().AsTask().WaitAsync(PrazoDaCarga);
        public string? ProjetoComMapaRetido { get; set; }
        public void Falhar(string projeto) => _portas[projeto].SetResult(false);
        /// <summary>Libera só a leitura em curso: a próxima do mesmo projeto volta a esperar.</summary>
        public void Liberar(string projeto)
        {
            _portas.TryRemove(projeto, out var porta).Should().BeTrue();
            porta!.SetResult(true);
        }
        public void LiberarTodos() => _liberar.TrySetResult();

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            _git.ExecutarBrutoAsync(ArgumentosReais(args), cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos.Contains("log"))
            {
                Interlocked.Increment(ref _lidos);
                var porta = _portas.GetOrAdd(args.Repositorio, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
                _iniciados.Writer.TryWrite(args.Repositorio);
                try
                {
                    var liberada = await Task.WhenAny(porta.Task, _liberar.Task).WaitAsync(cancelar);
                    if (liberada == porta.Task && !await porta.Task)
                        return Resultado.Falha<SaidaProcesso>("Falha sintética no histórico");
                }
                catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _cancelados);
                    throw;
                }
            }
            else if (args.Repositorio == ProjetoComMapaRetido && args.Argumentos.Contains("rev-list"))
                await _liberar.Task.WaitAsync(cancelar);
            return await _git.ExecutarAsync(ArgumentosReais(args), cancelar);
        }

        GitArgs ArgumentosReais(GitArgs args)
        {
            var redirecionados = args.Argumentos.Aggregate(Git.Em(caminho), (novo, argumento) => novo.Argumento(argumento));
            return args.Entrada is { } entrada ? redirecionados.ComEntrada(entrada) : redirecionados;
        }
    }
}
