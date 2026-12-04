using System.Globalization;
using System.Text;
using GitStation.Core.Historico;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.Tests.NucleoGit;

public sealed class BuscaDeAlteracoesFiltrosTests : NucleoGitBase
{
    [Fact]
    public async Task Trecho_do_nome_encontra_branches_locais_e_remotas_sem_considerar_o_nome_do_remoto()
    {
        Repo.Rodar("switch", "-c", "feature/VENDAS-interno");
        Repo.Commitar("PedidoService.java", "CalculaVerba();\n", "Alteração local");
        Repo.Rodar("switch", "main");
        Repo.Rodar("switch", "-c", "temporaria");
        Repo.Commitar("PedidoService.java", "CalculaVerba();\n", "Alteração remota");
        Repo.Rodar("update-ref", "refs/remotes/origin/relatorio-vendas", "HEAD");
        Repo.Rodar("switch", "main");
        Repo.Commitar("PedidoService.java", "CalculaVerba();\n", "Alteração fora do filtro");
        Repo.Rodar("update-ref", "refs/remotes/VENDAS/outro", "HEAD");
        Repo.Rodar("symbolic-ref", "refs/remotes/VENDAS/HEAD", "refs/remotes/VENDAS/outro");

        var busca = new BuscaDeAlteracoes(GitExec);
        var filtro = new FiltroDeAlteracoes("PedidoService", "CalculaVerba", null, NomeDeBranch: "VeNdAs");
        var resultado = await busca.BuscarAsync(Repo.Caminho, filtro);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        resultado.Valor.Itens.Select(i => i.Assunto).Should().BeEquivalentTo("Alteração local", "Alteração remota");
        (await busca.BuscarAsync(Repo.Caminho, filtro with { NomeDeBranch = "nunca-existiu" })).Valor.Itens.Should().BeEmpty();
    }

    [Fact]
    public async Task Intervalo_exato_inclui_as_pontas_e_encontra_ancestral_recente_apos_commit_antigo()
    {
        var escritor = new StringBuilder("feature done\n");
        var raiz = Repo.Rodar("rev-parse", "HEAD");
        var inicio = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var fim = inicio.AddDays(1).AddSeconds(-1);
        Commit(escritor, "main", inicio, "Na abertura", raiz);
        Commit(escritor, "main", inicio.AddDays(-10), "Ancestor com data fora da faixa");
        Commit(escritor, "main", fim, "No encerramento");
        Commit(escritor, "main", fim.AddSeconds(1), "Depois do intervalo");
        await ImportarAsync(escritor);

        var busca = new BuscaDeAlteracoes(GitExec);
        var filtro = new FiltroDeAlteracoes("PedidoService", "", inicio, Ate: fim, PeriodoExato: true);
        var resultado = await busca.BuscarAsync(Repo.Caminho, filtro);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        resultado.Valor.Itens.Select(i => i.Assunto).Should().BeEquivalentTo("Na abertura", "No encerramento");
        (await busca.BuscarAsync(Repo.Caminho, filtro with { Desde = fim.AddDays(1) })).EhOk.Should().BeFalse();
    }

    [Theory]
    [InlineData("git version 2.36.6.windows.1", true, false, "exige Git 2.37", "--version")]
    [InlineData("git version 2.37.0.windows.1", true, true, "", "--since-as-filter=")]
    [InlineData("git version 2.36.6.windows.1", false, true, "", "--since=")]
    [InlineData("desconhecida", true, false, "confirmar a versão", "--version")]
    public async Task Periodo_exato_verifica_a_versao_antes_do_log(string versao, bool exato, bool sucesso, string erro, string opcao)
    {
        var runner = new RunnerFalso(comando => comando.Argumentos.Contains("--version") ? RunnerFalso.Saida(0, versao) : RunnerFalso.Saida(0));
        var busca = new BuscaDeAlteracoes(new GitExecutor(runner, new SshVazio()));
        var filtro = new FiltroDeAlteracoes("PedidoService", "", DateTimeOffset.UnixEpoch, PeriodoExato: exato);

        var resultado = await busca.BuscarAsync(Repo.Caminho, filtro);

        resultado.EhOk.Should().Be(sucesso);
        if (!sucesso) resultado.Erro.Causa.Should().Contain(erro);
        runner.Comandos.Should().HaveCount(exato && sucesso ? 2 : 1);
        runner.Comandos[^1].Argumentos.Should().Contain(a => a.StartsWith(opcao, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Centenas_de_branches_distintas_nao_estouram_a_linha_de_comando_e_preservam_o_limite()
    {
        var entrada = new StringBuilder("feature done\n");
        var raiz = Repo.Rodar("rev-parse", "HEAD");
        var agora = DateTimeOffset.UtcNow;
        for (var i = 0; i < 950; i++)
            Commit(entrada, $"feature/VENDAS-{i}", agora.AddSeconds(i), $"Entrega {i}", raiz);
        await ImportarAsync(entrada);

        var busca = new BuscaDeAlteracoes(GitExec);
        var resultado = await busca.BuscarAsync(Repo.Caminho, new("PedidoService", "CalculaVerba", null, NomeDeBranch: "vendas"));
        resultado.EhOk.Should().BeTrue(resultado.ToString());
        resultado.Valor.Truncada.Should().BeTrue();
        resultado.Valor.Itens.Should().HaveCount(BuscaDeAlteracoes.MaximoDeCommits);
        resultado.Valor.Itens.Select(i => i.Hash).Should().OnlyHaveUniqueItems();

        var amplo = await busca.BuscarAsync(Repo.Caminho, new("PedidoService", "CalculaVerba", null, TodasReferencias: true));
        amplo.EhOk.Should().BeTrue(amplo.ToString());
        amplo.Valor.Truncada.Should().BeTrue();
        amplo.Valor.Itens.Should().HaveCount(BuscaDeAlteracoes.MaximoDeCommits);
    }

    sealed class SshVazio : IAmbienteSsh
    {
        public Task<IReadOnlyDictionary<string, string?>> ObterAsync(CancellationToken cancelar = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(new Dictionary<string, string?>());
    }

    async Task ImportarAsync(StringBuilder entrada)
    {
        entrada.Append("done\n");
        var args = Git.Em(Repo.Caminho).Comando("fast-import").Opcao("--quiet").ComEntrada(Encoding.UTF8.GetBytes(entrada.ToString()));
        var resultado = await GitExec.ExecutarAsync(args);
        resultado.EhOk.Should().BeTrue(resultado.ToString());
    }

    static void Commit(StringBuilder entrada, string branch, DateTimeOffset data, string assunto, string? pai = null)
    {
        entrada.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\ncommitter Teste <teste@local> {data.ToUnixTimeSeconds()} +0000\n");
        AnexarDados(entrada, assunto + "\n");
        if (pai is not null) entrada.Append(CultureInfo.InvariantCulture, $"from {pai}\n");
        entrada.Append("M 100644 inline PedidoService.java\n");
        AnexarDados(entrada, $"CalculaVerba(); // {assunto}\n");
        entrada.Append('\n');
    }

    static void AnexarDados(StringBuilder entrada, string dados) =>
        entrada.Append(CultureInfo.InvariantCulture, $"data {Encoding.UTF8.GetByteCount(dados)}\n{dados}");
}
