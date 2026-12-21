using System.Text;
using System.Threading.Channels;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.CherryPick;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    [Fact]
    public void Recarga_cancela_mapa_anterior_e_ignora_resultado_fora_de_ordem()
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado();
        var hash = repo.Rodar("rev-parse", "HEAD");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), null!);
            var abertura = painel.CarregarAsync("HEAD", merges: true);
            var antiga = await git.ProximaLeituraAsync();
            var recarga = painel.CarregarAsync("HEAD", merges: true, atualizarBranches: true);
            var atual = await git.ProximaLeituraAsync();

            atual.Responder(hash, "nova");
            await recarga;
            var mapa = painel.Mapa;
            antiga.Responder(hash, "antiga");
            await abertura;

            antiga.Token.IsCancellationRequested.Should().BeTrue();
            atual.Token.IsCancellationRequested.Should().BeFalse();
            painel.Mapa.Should().BeSameAs(mapa);
            painel.Mapa!.De(hash).Should().Equal("nova");
            painel.Visao!.Cast<LinhaDeCommit>().Single().Mapa.Should().BeSameAs(mapa);
        });
    }

    [Fact]
    public void Troca_de_aba_e_consulta_reutilizam_mapa_em_curso()
    {
        using var repo = RepositorioDescartavel.Criar();
        using var outro = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado();
        var hash = repo.Rodar("rev-parse", "HEAD");
        var hashDaOutraAba = outro.Rodar("rev-parse", "HEAD");
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var leitor = new LeitorDeHistorico(git);
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), leitor, null!);
            using var outraAba = new PainelDeHistorico(outro.ComoProjeto("outra"), leitor, null!);
            var abertura = painel.CarregarAsync("HEAD", merges: true);
            var primeira = await git.ProximaLeituraAsync();
            painel.Visivel = false;
            var abrirOutra = outraAba.CarregarAsync("HEAD", merges: true);
            var segunda = await git.ProximaLeituraAsync();
            segunda.Responder(hashDaOutraAba, "outra");
            await abrirOutra;

            painel.Visivel = true;
            outraAba.Visivel = false;
            var consulta = painel.CarregarAsync("main", merges: false);
            primeira.Responder(hash, "compartilhada");
            await Task.WhenAll(abertura, consulta).WaitAsync(PrazoMapa);

            primeira.Token.IsCancellationRequested.Should().BeFalse();
            git.QuantidadeLeituras.Should().Be(2);
            painel.Mapa!.De(hash).Should().Equal("compartilhada");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fechamento_cancela_mapa_e_nenhuma_linha_recebe_resposta_tardia(bool respeitaCancelamento)
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado(respeitaCancelamento);
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), null!);
            var visao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            painel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PainelDeHistorico.Visao) && painel.Visao is not null) visao.TrySetResult();
            };
            var abertura = painel.CarregarAsync("HEAD", merges: true);
            var leitura = await git.ProximaLeituraAsync();
            await visao.Task.WaitAsync(PrazoMapa);
            var linha = painel.Visao!.Cast<LinhaDeCommit>().Single();

            var notificacoes = 0;
            painel.Dispose();
            painel.PropertyChanged += (_, _) => notificacoes++;
            if (respeitaCancelamento && leitura.Token.IsCancellationRequested)
            {
                await leitura.Cancelada.Task.WaitAsync(PrazoMapa);
                var threadDoCancelamento = await leitura.ThreadDoCancelamento.Task.WaitAsync(PrazoMapa);
                threadDoCancelamento.Should().NotBe(Environment.CurrentManagedThreadId);
            }
            leitura.Responder(linha.Commit.Hash, "tardia");
            await abertura.WaitAsync(PrazoMapa);

            leitura.Token.IsCancellationRequested.Should().BeTrue();
            painel.Visao.Should().BeNull();
            painel.Mapa.Should().BeNull();
            linha.Mapa.Should().BeNull();
            notificacoes.Should().Be(0);
        });
    }

    [Fact]
    public void Falha_do_mapa_preserva_consulta_de_branches_do_commit()
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git), somenteConsulta: true);
            await painel.CarregarAsync("HEAD", merges: true);
            painel.Selecionada = painel.Visao!.Cast<LinhaDeCommit>().Single();
            var consultar = painel.VerBranchesAsync();
            var leitura = await git.ProximaLeituraAsync();
            leitura.Resposta.SetResult(Resultado.Falha<SaidaProcesso>("falha simulada na leitura de refs"));
            await consultar;

            painel.Mapa.Should().BeNull();
            painel.Branches.Should().Contain("main");
            leitura.Token.IsCancellationRequested.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Consulta_individual_durante_recarga_respeita_a_validade_do_mapa(bool atualizarBranches)
    {
        using var repo = RepositorioDescartavel.Criar();
        var git = new GitComMapaControlado();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var painel = new PainelDeHistorico(repo.ComoProjeto(), new LeitorDeHistorico(git), new LeitorDeDetalhes(git), somenteConsulta: true);
            await painel.CarregarAsync("HEAD", merges: true);
            var linha = painel.Selecionada = painel.Visao!.Cast<LinhaDeCommit>().Single();
            var consultar = painel.VerBranchesAsync();
            var leitura = await git.ProximaLeituraAsync();

            var liberarLog = git.LiberarLog = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var recarga = painel.CarregarAsync("HEAD", merges: true, atualizarBranches);
            try
            {
                leitura.Responder(linha.Commit.Hash, "mapeada");
                await consultar.WaitAsync(PrazoMapa);

                painel.Selecionada.Should().BeSameAs(linha);
                if (atualizarBranches)
                {
                    painel.Branches.Should().BeEmpty();
                    painel.MostraBranches.Should().BeFalse();
                    painel.EstadoDasBranches.Should().BeEmpty();
                }
                else
                {
                    painel.Branches.Should().Equal("mapeada");
                    painel.MostraBranches.Should().BeTrue();
                }
                git.TotalBuscasIndividuais.Should().Be(0);
            }
            finally
            {
                liberarLog.SetResult();
                await recarga.WaitAsync(PrazoMapa);
            }
        });
    }

    static readonly TimeSpan PrazoMapa = TimeSpan.FromSeconds(10);

    sealed class GitComMapaControlado(bool respeitaCancelamento = false) : IGit
    {
        readonly GitExecutor _git = GitDeTeste.Criar();
        readonly Channel<LeituraControlada> _leituras = Channel.CreateUnbounded<LeituraControlada>();
        int _quantidadeLeituras;
        int _buscasIndividuais;

        public TaskCompletionSource? LiberarLog { get; set; }
        public int TotalBuscasIndividuais => Volatile.Read(ref _buscasIndividuais);

        public int QuantidadeLeituras => Volatile.Read(ref _quantidadeLeituras);

        public Task<LeituraControlada> ProximaLeituraAsync() => _leituras.Reader.ReadAsync().AsTask().WaitAsync(PrazoMapa);

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            _git.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos[0] == "log" && LiberarLog is { } liberarLog)
                await liberarLog.Task.WaitAsync(PrazoMapa, cancelar);
            if (args.Argumentos.Contains("--contains")) Interlocked.Increment(ref _buscasIndividuais);
            if (!args.Argumentos.Contains("--format=%(objectname) %(refname)"))
                return await _git.ExecutarAsync(args, cancelar);
            var leitura = new LeituraControlada(cancelar);
            Interlocked.Increment(ref _quantidadeLeituras);
            using var registro = cancelar.Register(() =>
            {
                leitura.ThreadDoCancelamento.TrySetResult(Environment.CurrentManagedThreadId);
                if (respeitaCancelamento) leitura.Resposta.TrySetCanceled(cancelar);
            });
            await _leituras.Writer.WriteAsync(leitura, CancellationToken.None);
            try
            {
                return await leitura.Resposta.Task.WaitAsync(PrazoMapa, CancellationToken.None);
            }
            catch (OperationCanceledException) when (cancelar.IsCancellationRequested)
            {
                leitura.Cancelada.SetResult();
                throw;
            }
        }
    }

    sealed record LeituraControlada(CancellationToken Token)
    {
        public TaskCompletionSource<Resultado<SaidaProcesso>> Resposta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelada { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<int> ThreadDoCancelamento { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Responder(string hash, string branch) =>
            Resposta.TrySetResult(Resultado.Ok(new SaidaProcesso(0, Encoding.UTF8.GetBytes($"{hash} refs/heads/{branch}\n"), [], TimeSpan.Zero)));
    }
}
