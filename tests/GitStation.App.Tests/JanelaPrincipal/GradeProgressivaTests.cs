using System.Collections.Concurrent;
using System.IO;
using System.Text;
using GitStation.App.Galeria;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using GitStation.Core.Saida;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>
/// Leitura da situação com um projeto lento: cada linha recebe a sua assim que o projeto é lido, sem esperar o mais lento, com o
/// leitor real sobre um git controlado pelo teste (pastas com <c>.git</c> vazio, nenhum processo).
/// </summary>
public sealed class GradeProgressivaTests : IDisposable
{
    readonly CoordenadorDeOperacoes _coordenador = new(new ExecutorDeOperacoes(), new SaidaDeOperacoes());
    readonly DirectoryInfo _pasta = Directory.CreateTempSubdirectory("gs-progressiva-");
    readonly Projeto[] _projetos;
    readonly GitControlado _git = new();

    public GradeProgressivaTests() =>
        _projetos = [.. new[] { "alfa", "beta", "gama" }.Select(nome =>
        {
            var caminho = Path.Combine(_pasta.FullName, nome);
            Directory.CreateDirectory(Path.Combine(caminho, ".git"));
            return new Projeto(nome, caminho);
        })];

    public void Dispose()
    {
        _coordenador.Dispose();
        _pasta.Delete(recursive: true);
    }

    GradeDeProjetosViewModel Grade(params Projeto[] projetos) =>
        new(new ProjetosEmMemoria(projetos.Length > 0 ? projetos : _projetos), new ConfiguracaoDeExemplo(),
            new LeitorDeSituacao(new LeitorDeEstado(_git), _git), _coordenador);

    [Fact]
    public void Projeto_lento_nao_segura_as_linhas_ja_lidas_e_F5_e_foco_durante_a_leitura_sao_absorvidos()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var grade = Grade();
            var linhas = grade.Visiveis.ToList();
            var mudancasNasLinhas = 0;
            grade.Visiveis.CollectionChanged += (_, _) => mudancasNasLinhas++;

            var leitura = grade.LerAsync();
            _git.Liberar(_projetos[0]);
            _git.Liberar(_projetos[1]);
            (await AteAsync(() => linhas[0].Situacao is not null && linhas[1].Situacao is not null))
                .Should().BeTrue("alfa e beta já foram lidos: a grade não espera o gama");
            linhas[0].Branch.Should().Be("s14-lenta");
            linhas[2].AguardandoSituacao.Should().BeTrue();
            grade.Lendo.Should().BeTrue();
            await grade.AtualizarAsync();
            await grade.AtualizarAoFocarAsync();

            _git.Liberar(_projetos[2]);
            await leitura;
            grade.Visiveis.Should().Equal(linhas, "a leitura só preenche as linhas: a seleção da grade continua no mesmo objeto");
            grade.Visiveis.Should().OnlyContain(i => i.Situacao != null && i.Branch == "s14-lenta");
            mudancasNasLinhas.Should().Be(0);
            _git.Status.Should().Be(3, "F5 e foco durante a leitura não pedem outra");
            grade.Lendo.Should().BeFalse();
        });
    }

    [Fact]
    public void Busca_ativa_mostra_cada_linha_quando_a_situacao_lida_casa()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            using var grade = Grade();
            grade.Busca = "s14-lenta";
            grade.Visiveis.Should().BeEmpty("a branch só é conhecida depois da leitura");

            var leitura = grade.LerAsync();
            _git.Liberar(_projetos[1]);
            (await AteAsync(() => grade.Visiveis.Count == 1)).Should().BeTrue("beta já casa com a busca");
            grade.Visiveis.Single().Nome.Should().Be("beta");

            _git.Liberar(_projetos[0]);
            _git.Liberar(_projetos[2]);
            await leitura;
            grade.Visiveis.Select(i => i.Nome).Should().Equal("alfa", "beta", "gama");
        });
    }

    [Fact]
    public void Fechar_durante_a_leitura_lenta_cancela_e_nada_chega_depois()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var grade = Grade();
            var linhas = grade.Visiveis.ToList();
            var leitura = grade.LerAsync();
            _git.Liberar(_projetos[0]);
            (await AteAsync(() => linhas[0].Situacao is not null && _git.Status == 3))
                .Should().BeTrue("os três status precisam estar em andamento antes de fechar");

            grade.Dispose();
            _git.Tokens.Should().OnlyContain(t => t.IsCancellationRequested, "o git da leitura prende a pasta do projeto");
            _git.Liberar(_projetos[1]);
            _git.Liberar(_projetos[2]);
            await leitura.WaitAsync(TimeSpan.FromSeconds(5));
            await AteAsync(() => false, vezes: 5);

            linhas.Skip(1).Should().OnlyContain(i => i.AguardandoSituacao, "a grade fechada não publica leitura tardia");
            grade.Lendo.Should().BeFalse();
            _git.Status.Should().Be(3);
        });
    }

    [Fact]
    public void Erro_no_meio_da_leitura_preserva_as_linhas_ja_lidas_e_o_F5_seguinte_le_todas()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var comVersao = _projetos[2] with { FonteDaVersao = new("versao.txt") };
            using var grade = Grade(_projetos[0], _projetos[1], comVersao);
            var linhas = grade.Visiveis.ToList();
            _git.FalharVersao = true;

            var leitura = grade.LerAsync();
            _git.Liberar(_projetos[0]);
            _git.Liberar(_projetos[1]);
            (await AteAsync(() => linhas[0].Situacao is not null && linhas[1].Situacao is not null)).Should().BeTrue();
            _git.Liberar(comVersao);
            await FluentActions.Awaiting(() => leitura).Should().ThrowAsync<InvalidOperationException>();
            grade.Lendo.Should().BeFalse();
            linhas[2].AguardandoSituacao.Should().BeTrue("a leitura do gama falhou");

            _git.FalharVersao = false;
            await grade.AtualizarAsync();
            grade.Visiveis.Should().Equal(linhas).And.OnlyContain(i => i.Situacao != null);
        });
    }

    /// <summary>Espera a condição deixando o dispatcher livre (sem tempo como critério: o limite só evita travar o teste).</summary>
    static async Task<bool> AteAsync(Func<bool> condicao, int vezes = 300)
    {
        for (var i = 0; i < vezes && !condicao(); i++) await Task.Delay(10);
        return condicao();
    }

    /// <summary>Status v2 de cada pasta só sai quando o teste libera; a versão pode falhar de propósito.</summary>
    sealed class GitControlado : IGit
    {
        readonly ConcurrentDictionary<string, TaskCompletionSource> _portoes = new(StringComparer.OrdinalIgnoreCase);
        int _status;

        public ConcurrentQueue<CancellationToken> Tokens { get; } = new();
        public int Status => _status;
        public bool FalharVersao { get; set; }

        public void Liberar(Projeto projeto) => Portao(projeto.Caminho).TrySetResult();

        TaskCompletionSource Portao(string pasta) =>
            _portoes.GetOrAdd(Path.GetFullPath(pasta), _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        public async Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Tokens.Enqueue(cancelar);
            if (args.Argumentos.Contains("cat-file"))
                return FalharVersao ? throw new InvalidOperationException("git indisponível") : new(1, [], [], TimeSpan.Zero);
            Interlocked.Increment(ref _status);
            await Portao(args.Repositorio).Task.WaitAsync(cancelar);
            return new(0, Encoding.UTF8.GetBytes("# branch.oid 0123456789abcdef\n# branch.head s14-lenta\n"), [], TimeSpan.Zero);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) =>
            throw new NotSupportedException();
    }
}
