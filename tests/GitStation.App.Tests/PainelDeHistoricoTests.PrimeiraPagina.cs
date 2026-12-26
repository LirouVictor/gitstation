using GitStation.App.Modulos.CherryPick;
using GitStation.Core;
using GitStation.Core.Historico;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed partial class PainelDeHistoricoTests
{
    public enum Intercalacao { AntesDeAFotoLer, DepoisDaFoto, DepoisDoLog, DepoisDaConfirmacao }

    [Fact]
    public void Primeira_pagina_abre_o_processo_do_log_enquanto_fotografa_as_refs()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPrimeiraPagina();
            await ImportarPaginacaoAsync(repo.Caminho, git.Interno, 601);
            var leitor = new LeitorDeHistorico(git);
            using var painel = PainelPaginado(repo, git, leitor);
            var sobrepos = false;
            git.AntesDaFoto = async () => sobrepos = await git.LeituraAbertaAsync(TimeSpan.FromSeconds(5));

            await painel.CarregarAsync("volume", merges: true);

            sobrepos.Should().BeTrue();
            git.Comandos.Should().BeEquivalentTo(["for-each-ref", "log", "for-each-ref"]);
            ConferirTrecho(painel, (await new LeitorDeHistorico(git.Interno).LerAsync(repo.Caminho, "volume")).Valor.Take(300).ToArray());
        });
    }

    [Theory]
    [InlineData("volume", Intercalacao.AntesDeAFotoLer, false)]
    [InlineData("volume", Intercalacao.AntesDeAFotoLer, true)]
    [InlineData("", Intercalacao.AntesDeAFotoLer, false)]
    [InlineData("volume", Intercalacao.DepoisDaFoto, true)]
    [InlineData("", Intercalacao.DepoisDaFoto, false)]
    [InlineData("volume", Intercalacao.DepoisDoLog, false)]
    [InlineData("volume", Intercalacao.DepoisDaConfirmacao, true)]
    public void Ref_que_muda_durante_a_primeira_pagina_nunca_deixa_um_log_velho_com_a_revisao_nova(
        string escopo, Intercalacao momento, bool soTag)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPrimeiraPagina();
            await ImportarPaginacaoAsync(repo.Caminho, git.Interno, 901);
            using var painel = PainelPaginado(repo, git, new LeitorDeHistorico(git));
            var integral = new LeitorDeHistorico(git.Interno);
            var antiga = (await integral.LerAsync(repo.Caminho, escopo)).Valor;
            Task Mudar() => MudarRefsAsync(repo.Caminho, git.Interno, soTag);
            switch (momento)
            {
                // Um log que resolvesse as refs ao nascer já teria lido a revisão velha quando a foto lê a nova.
                case Intercalacao.AntesDeAFotoLer:
                    git.AntesDaFoto = async () =>
                    {
                        if (await git.LeituraAbertaAsync(TimeSpan.FromSeconds(1))) await Task.Delay(500);
                        await Mudar();
                    };
                    break;
                case Intercalacao.DepoisDaFoto: git.DepoisDaFoto = Mudar; break;
                case Intercalacao.DepoisDoLog: git.DepoisDaLeitura = Mudar; break;
            }
            var publicados = TamanhosPublicados(painel);

            await painel.CarregarAsync(escopo, merges: true);
            publicados.Should().Equal(300);
            if (momento == Intercalacao.DepoisDaConfirmacao)
            {
                ConferirTrecho(painel, antiga.Take(300).ToArray());
                await Mudar();
                await painel.CarregarMaisAsync();
                publicados.Should().Equal(300, 300);
            }

            var atual = (await integral.LerAsync(repo.Caminho, escopo)).Valor;
            atual.Take(300).Should().Contain(c => c.Refs.Contains("tag: nova"));
            ConferirTrecho(painel, atual.Take(300).ToArray());
            await painel.CarregarMaisAsync();
            ConferirTrecho(painel, atual.Take(600).ToArray());
            git.EmCurso.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(1)] // a próxima ampliação fixa a ordem
    [InlineData(5)] // a próxima ampliação lê um lote de hashes já conhecidos
    public void Tag_criada_enquanto_a_ampliacao_fotografa_reinicia_e_descarta_o_lote(int paginas)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPrimeiraPagina();
            await ImportarPaginacaoAsync(repo.Caminho, git.Interno, 1801);
            using var painel = PainelPaginado(repo, git, new LeitorDeHistorico(git));
            await painel.CarregarAsync("volume", merges: true);
            for (var i = 1; i < paginas; i++) await painel.CarregarMaisAsync();
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(paginas * 300);
            var publicados = TamanhosPublicados(painel);
            git.AntesDaFoto = async () =>
            {
                if (await git.LeituraAbertaAsync(TimeSpan.FromSeconds(1))) await Task.Delay(500);
                await MudarRefsAsync(repo.Caminho, git.Interno, soTag: true);
            };

            await painel.CarregarMaisAsync();

            var atual = (await new LeitorDeHistorico(git.Interno).LerAsync(repo.Caminho, "volume")).Valor;
            publicados.Should().Equal(300);
            ConferirTrecho(painel, atual.Take(300).ToArray());
            await painel.CarregarMaisAsync();
            ConferirTrecho(painel, atual.Take(600).ToArray());
            git.EmCurso.Should().Be(0);
        });
    }

    [Fact]
    public void Falha_da_primeira_foto_encerra_a_leitura_e_permite_tentar_novamente()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPrimeiraPagina();
            await ImportarPaginacaoAsync(repo.Caminho, git.Interno, 601);
            using var painel = PainelPaginado(repo, git, new LeitorDeHistorico(git));
            git.FalharProximaFoto = true;

            await painel.CarregarAsync("volume", merges: true).WaitAsync(PrazoMapa);

            painel.Status.Should().Contain(GitDaPrimeiraPagina.FalhaSimulada);
            painel.Visao.Should().BeNull();
            painel.PodeCarregarMais.Should().BeFalse();
            git.EmCurso.Should().Be(0);

            await painel.CarregarAsync("volume", merges: true);
            painel.Visao!.Cast<LinhaDeCommit>().Should().HaveCount(300);
            painel.PodeCarregarMais.Should().BeTrue();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fechar_ou_trocar_a_consulta_durante_a_primeira_foto_encerra_os_processos(bool fechar)
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var git = new GitDaPrimeiraPagina();
            await ImportarPaginacaoAsync(repo.Caminho, git.Interno, 601);
            using var painel = PainelPaginado(repo, git, new LeitorDeHistorico(git));
            var publicados = TamanhosPublicados(painel);
            var presa = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            git.AntesDaFoto = async () =>
            {
                await git.LeituraAbertaAsync(TimeSpan.FromMilliseconds(500));
                presa.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, git.TokenDaFoto);
            };
            var primeira = painel.CarregarAsync("volume", merges: true);
            await presa.Task.WaitAsync(PrazoMapa);

            if (fechar) painel.Dispose();
            else await painel.CarregarAsync("main", merges: true).WaitAsync(PrazoMapa);
            await primeira.WaitAsync(PrazoMapa);

            git.EmCurso.Should().Be(0);
            if (fechar) publicados.Should().BeEmpty();
            else
            {
                publicados.Should().ContainSingle();
                ConferirTrecho(painel, (await new LeitorDeHistorico(git.Interno).LerAsync(repo.Caminho, "main")).Valor);
            }
        });
    }

    static List<int> TamanhosPublicados(PainelDeHistorico painel)
    {
        var tamanhos = new List<int>();
        painel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PainelDeHistorico.Visao) && painel.Visao is { } visao)
                tamanhos.Add(visao.Cast<LinhaDeCommit>().Count());
        };
        return tamanhos;
    }

    static async Task MudarRefsAsync(string repo, IGit git, bool soTag)
    {
        if (!soTag) await ImportarPaginacaoAsync(repo, git, 1, anterior: 2000);
        await RodarPaginacaoAsync(git, Git.Em(repo).Comando("update-ref").Argumento("refs/tags/nova").Argumento("volume"));
    }

    /// <summary>Git real com pontos de parada em volta da fotografia e da leitura. Cada gancho vale uma vez.</summary>
    sealed class GitDaPrimeiraPagina : IGit
    {
        public const string FalhaSimulada = "falha simulada na foto";
        readonly object _trava = new();
        TaskCompletionSource _leituraAberta = NovaEspera();
        int _emCurso;

        public GitExecutor Interno { get; } = GitDeTeste.Criar();
        public Func<Task>? AntesDaFoto { get; set; }
        public Func<Task>? DepoisDaFoto { get; set; }
        public Func<Task>? DepoisDaLeitura { get; set; }
        public bool FalharProximaFoto { get; set; }
        public CancellationToken TokenDaFoto { get; private set; }
        public List<string> Comandos { get; } = [];
        public int EmCurso => Volatile.Read(ref _emCurso);

        static TaskCompletionSource NovaEspera() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Se um log ou rev-list já tem processo aberto, esperando até o prazo.</summary>
        public async Task<bool> LeituraAbertaAsync(TimeSpan prazo)
        {
            try { await _leituraAberta.Task.WaitAsync(prazo); }
            catch (TimeoutException) { return false; }
            return true;
        }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            Interno.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            var comando = args.Argumentos[0];
            lock (_trava) Comandos.Add(comando);
            Interlocked.Increment(ref _emCurso);
            try
            {
                return comando switch
                {
                    "for-each-ref" => await FotografarAsync(args, cancelar),
                    "log" or "rev-list" => await LerAsync(args, cancelar),
                    _ => await Interno.ExecutarAsync(args, cancelar),
                };
            }
            finally { Interlocked.Decrement(ref _emCurso); }
        }

        async Task<Resultado<SaidaProcesso>> FotografarAsync(GitArgs args, CancellationToken cancelar)
        {
            TokenDaFoto = cancelar;
            if (AntesDaFoto is { } antes)
            {
                (AntesDaFoto, _leituraAberta) = (null, _leituraAberta.Task.IsCompleted ? NovaEspera() : _leituraAberta);
                await antes();
            }
            if (FalharProximaFoto)
            {
                FalharProximaFoto = false;
                return Resultado.Falha<SaidaProcesso>(FalhaSimulada);
            }
            var saida = await Interno.ExecutarAsync(args, cancelar);
            if (DepoisDaFoto is { } depois)
            {
                DepoisDaFoto = null;
                await depois();
            }
            return saida;
        }

        async Task<Resultado<SaidaProcesso>> LerAsync(GitArgs args, CancellationToken cancelar)
        {
            var leitura = Interno.ExecutarAsync(args, cancelar); // o processo nasce antes de a tarefa voltar
            _leituraAberta.TrySetResult();
            var saida = await leitura;
            if (DepoisDaLeitura is { } depois)
            {
                DepoisDaLeitura = null;
                await depois();
            }
            return saida;
        }
    }
}
