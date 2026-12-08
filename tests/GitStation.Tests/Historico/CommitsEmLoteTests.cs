using System.Collections.Concurrent;
using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

/// <summary>Vários commits lidos com poucos processos de git, com o mesmo resultado da leitura um a um.</summary>
public sealed class CommitsEmLoteTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly GitContado _git = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    sealed class GitContado(IGit git) : IGit
    {
        public ConcurrentQueue<string> Comandos { get; } = new();

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Comandos.Enqueue(args.ToString());
            return git.ExecutarBrutoAsync(args, cancelar);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            Comandos.Enqueue(args.ToString());
            return git.ExecutarAsync(args, cancelar);
        }
    }

    string[] CriarCommits(int quantidade)
    {
        _repo.Rodar("checkout", "-q", "-b", "lote");
        for (var i = 0; i < quantidade; i++) _repo.Commitar($"lote{i}.txt", $"{i}\n", $"commit {i} do lote");
        return _repo.Rodar("log", "--format=%H", "-n", quantidade.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(h => h.Trim()).ToArray();
    }

    [Fact]
    public async Task Le_trinta_commits_num_processo_so_na_ordem_pedida()
    {
        var hashes = CriarCommits(30).Reverse().ToArray();
        var leitor = new LeitorDeHistorico(_git);

        var lidos = await leitor.LerCommitsAsync(_repo.Caminho, hashes);

        _git.Comandos.Should().ContainSingle();
        lidos.Select(c => c.Hash).Should().Equal(hashes);
        lidos.Select(c => c.Assunto).Should().Equal(Enumerable.Range(0, 30).Select(i => $"commit {i} do lote"));
        lidos[0].Should().Be(await new LeitorDeHistorico(GitDeTeste.Criar()).LerCommitAsync(_repo.Caminho, hashes[0]));
    }

    [Fact]
    public async Task Commit_que_nao_existe_volta_so_com_o_hash_sem_derrubar_os_outros()
    {
        var hashes = CriarCommits(2);
        const string ausente = "0123456789abcdef0123456789abcdef01234567";

        var lidos = await new LeitorDeHistorico(_git).LerCommitsAsync(_repo.Caminho, [hashes[0], ausente, hashes[1]]);

        lidos.Select(c => c.Assunto).Should().Equal("commit 1 do lote", "", "commit 0 do lote");
        lidos[1].Curto.Should().Be(ausente[..9]);
    }

    [Fact]
    public async Task Branches_de_muitos_commits_usam_o_mapa_e_dao_o_mesmo_que_um_branch_contains_por_commit()
    {
        var hashes = CriarCommits(12);
        _repo.Rodar("branch", "outra", hashes[5]);
        var umAUm = new LeitorDeHistorico(GitDeTeste.Criar());
        var esperado = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var hash in hashes) esperado[hash] = await umAUm.BranchesDoCommitAsync(_repo.Caminho, hash);

        var lidas = await new LeitorDeHistorico(_git).BranchesDosCommitsAsync(_repo.Caminho, hashes);

        _git.Comandos.Should().HaveCount(2);
        foreach (var hash in hashes) lidas[hash].Should().BeEquivalentTo(esperado[hash], hash);
        lidas[hashes[5]].Should().Contain(["lote", "outra"]);
    }

    [Fact]
    public async Task Com_o_mapa_da_grade_nao_roda_git_e_com_um_commit_so_nao_monta_mapa()
    {
        var hashes = CriarCommits(3);
        var leitor = new LeitorDeHistorico(_git);
        var mapa = (await new LeitorDeHistorico(GitDeTeste.Criar()).MontarMapaAsync(_repo.Caminho)).Valor;

        var origens = await leitor.OndeEstaoAsync(_repo.Caminho, hashes, mapa);
        _git.Comandos.Should().BeEmpty();
        origens[hashes[0]].Should().Be("lote");

        await leitor.OndeEstaoAsync(_repo.Caminho, [hashes[0]]);
        _git.Comandos.Should().ContainSingle().Which.Should().Contain("--contains");
    }
}
