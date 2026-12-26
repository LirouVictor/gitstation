using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.IO;
using System.Text;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core;
using GitStation.Core.Armazenamento;
using GitStation.Core.Estado;
using GitStation.Core.Operacoes;
using GitStation.Core.Processos;
using GitStation.Core.Projetos;
using GitStation.Core.Repos;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>
/// A lateral durante a leitura, com a composição real e um git controlado pelo teste (pastas com <c>.git</c> mínimo, nenhum
/// processo): a saúde dos grupos acompanha cada projeto lido, o cartão Esquecidos espera o fim e o estado final é o da leitura inteira.
/// </summary>
public sealed class LateralProgressivaTests : IDisposable
{
    static readonly string[] Nomes = ["alfa", "beta", "gama"];
    readonly DirectoryInfo _pasta = Directory.CreateTempSubdirectory("gs-lateral-progressiva-");
    readonly GitControlado _git = new();

    string Raiz => Path.Combine(_pasta.FullName, "projetos");

    public LateralProgressivaTests()
    {
        foreach (var nome in Nomes)
        {
            var git = Path.Combine(Raiz, nome, ".git");
            Directory.CreateDirectory(git);
            if (nome != "beta") GuardarStash(nome, 1);
            if (nome != "gama") continue;
            Directory.CreateDirectory(Path.Combine(git, "refs", "heads"));
            File.WriteAllText(Path.Combine(git, "refs", "heads", "velha"), "0123456789abcdef\n");
            File.WriteAllText(Path.Combine(git, "config"), "[branch \"velha\"]\n\tremote = origin\n\tmerge = refs/heads/velha\n");
        }
    }

    public void Dispose() => _pasta.Delete(recursive: true);

    void GuardarStash(string nome, int quantos)
    {
        var logs = Path.Combine(Raiz, nome, ".git", "logs", "refs");
        Directory.CreateDirectory(logs);
        File.WriteAllLines(Path.Combine(logs, "stash"), Enumerable.Range(0, quantos).Select(i => $"0 {i} Ana <ana@exemplo.invalid> {1767268800 + i} +0000\tWIP"));
    }

    /// <summary>A janela sem a janela: o ViewModel principal da composição real, com a grade lendo pelo git do teste.</summary>
    void ComATela(Func<JanelaPrincipalViewModel, Task> corpo) => WpfDeTeste.ExecutarAsync(async () =>
    {
        var dados = new PastaDeDados(Path.Combine(_pasta.FullName, "dados"));
        using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Raiz]), dados);
        using var coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), new GitStation.Core.Saida.SaidaDeOperacoes());
        using var grade = new GradeDeProjetosViewModel(servicos.GetRequiredService<IProjetos>(), servicos.GetRequiredService<IConfiguracaoDeProjetos>(),
            new LeitorDeSituacao(new LeitorDeEstado(_git), _git), coordenador);
        using var modelo = ActivatorUtilities.CreateInstance<JanelaPrincipalViewModel>(servicos, grade);
        await corpo(modelo);
    });

    static SaudeDoGrupo Todos(JanelaPrincipalViewModel modelo) => modelo.BarraLateral.Grupos.Single(g => g.EhTodos).Saude;

    static string[] Stashes(JanelaPrincipalViewModel modelo) => [.. modelo.BarraLateral.Stashes.Select(s => $"{s.Nome} {s.Quantidade}")];

    [Fact]
    public void Lateral_mostra_o_que_ja_foi_lido_sem_esperar_o_projeto_lento_e_termina_igual_a_leitura_inteira()
    {
        ComATela(async modelo =>
        {
            var (grade, lateral, lidas) = (modelo.Grade, modelo.BarraLateral, 0);
            grade.Lida += () => lidas++;
            var leitura = grade.LerAsync();
            _git.Liberar("alfa");
            _git.Liberar("beta");
            (await AteAsync(() => Todos(modelo).Lidos == 2)).Should().BeTrue("alfa e beta já foram lidos: a lateral não espera o gama");
            lateral.TemEsquecidos.Should().BeFalse("o cartão Esquecidos aparece uma vez, no fim, em vez de crescer a cada projeto");
            (lidas, grade.Lendo).Should().Be((0, true), "a leitura ainda não acabou");

            _git.Liberar("gama");
            await leitura;
            lidas.Should().Be(1);
            Todos(modelo).Should().Be(new SaudeDoGrupo(Limpos: 3, Alterados: 0, Atencao: 0));
            Stashes(modelo).Should().Equal("alfa 1", "gama 1");
            lateral.ProjetosParaLimpar.Select(p => p.Nome).Should().Equal("gama");
            _git.Status.Should().Be(3);
        });
    }

    [Fact]
    public void F5_troca_a_saude_de_cada_projeto_lido_mantem_a_dos_outros_e_refaz_os_esquecidos_uma_vez_no_fim()
    {
        ComATela(async modelo =>
        {
            foreach (var nome in Nomes) _git.Liberar(nome);
            await modelo.Grade.LerAsync();
            _git.Prender();
            _git.Extra = "? novo.txt\n";
            GuardarStash("beta", 2);
            var refeitas = 0;
            modelo.BarraLateral.Stashes.CollectionChanged += (_, e) => refeitas += e.Action == NotifyCollectionChangedAction.Reset ? 1 : 0;

            var leitura = modelo.Grade.AtualizarAsync();
            _git.Liberar("alfa");
            (await AteAsync(() => Todos(modelo).Alterados == 1)).Should().BeTrue("o alfa lido já conta como alterado");
            Todos(modelo).Limpos.Should().Be(2, "beta e gama mantêm a leitura anterior até a deles chegar");
            _git.Liberar("beta");
            (await AteAsync(() => Todos(modelo).Alterados == 2)).Should().BeTrue();
            refeitas.Should().Be(0);

            _git.Liberar("gama");
            await leitura;
            Todos(modelo).Should().Be(new SaudeDoGrupo(Limpos: 0, Alterados: 3, Atencao: 0));
            Stashes(modelo).Should().Equal("alfa 1", "beta 2", "gama 1");
            refeitas.Should().Be(1);
        });
    }

    [Fact]
    public void Fechar_durante_a_leitura_deixa_a_lateral_como_estava()
    {
        ComATela(async modelo =>
        {
            var lidas = 0;
            modelo.Grade.Lida += () => lidas++;
            var leitura = modelo.Grade.LerAsync();
            _git.Liberar("alfa");
            (await AteAsync(() => Todos(modelo).Lidos == 1 && _git.Status == 3)).Should().BeTrue();

            modelo.Grade.Dispose();
            _git.Liberar("beta");
            _git.Liberar("gama");
            await leitura.WaitAsync(TimeSpan.FromSeconds(5));
            await AteAsync(() => false, vezes: 5);
            (Todos(modelo).Lidos, lidas).Should().Be((1, 0), "a grade fechada não publica leitura tardia");
        });
    }

    [Fact]
    public void Erro_no_meio_mantem_o_que_a_lateral_ja_mostrou_e_o_F5_seguinte_completa()
    {
        ComATela(async modelo =>
        {
            _git.Prender();
            var leitura = modelo.Grade.LerAsync();
            _git.Liberar("alfa");
            (await AteAsync(() => Todos(modelo).Lidos == 1)).Should().BeTrue();
            _git.Falhar("beta");
            _git.Liberar("gama");
            await leitura;
            Todos(modelo).Should().Be(new SaudeDoGrupo(Limpos: 2, Alterados: 0, Atencao: 1), "o erro do beta vira situação dele");

            _git.Liberar("beta");
            await modelo.Grade.AtualizarAsync();
            Todos(modelo).Should().Be(new SaudeDoGrupo(Limpos: 3, Alterados: 0, Atencao: 0));
            Stashes(modelo).Should().Equal("alfa 1", "gama 1");
        });
    }

    /// <summary>Espera a condição deixando o dispatcher livre (sem tempo como critério: o limite só evita travar o teste).</summary>
    static async Task<bool> AteAsync(Func<bool> condicao, int vezes = 300)
    {
        for (var i = 0; i < vezes && !condicao(); i++) await Task.Delay(10);
        return condicao();
    }

    /// <summary>O status de cada pasta só sai quando o teste libera (ou falha, se ele pedir).</summary>
    sealed class GitControlado : IGit
    {
        ConcurrentDictionary<string, TaskCompletionSource<bool>> _portoes = new(StringComparer.OrdinalIgnoreCase);
        int _status;

        public int Status => _status;
        public string Extra { get; set; } = "";

        public void Prender() => _portoes = new(StringComparer.OrdinalIgnoreCase);
        public void Liberar(string nome) { if (!Portao(nome).TrySetResult(true)) (_portoes[nome] = Novo()).SetResult(true); }
        public void Falhar(string nome) => Portao(nome).TrySetResult(false);

        static TaskCompletionSource<bool> Novo() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> Portao(string nome) => _portoes.GetOrAdd(nome, _ => Novo());

        public async Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Interlocked.Increment(ref _status);
            if (!await Portao(Path.GetFileName(Path.TrimEndingDirectorySeparator(args.Repositorio))).Task.WaitAsync(cancelar)) throw new IOException("git indisponível");
            return new(0, Encoding.UTF8.GetBytes($"# branch.oid 0123456789abcdef\n# branch.head main\n{Extra}"), [], TimeSpan.Zero);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default) => throw new NotSupportedException();
    }
}
