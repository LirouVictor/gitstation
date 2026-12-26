using GitStation.Core.Repos;

namespace GitStation.Tests.Repos;

public sealed class VersaoGitTests
{
    [Theory]
    [InlineData("git version 2.44.1.windows.1", "2.44", true)]
    [InlineData("git version 2.9.5", "2.9", true)]
    [InlineData("git version 1.99.0", "1.99", true)]
    [InlineData("git version 2.45.0.windows.1", "2.45", false)]
    [InlineData("git version 2.45", "2.45", false)]
    [InlineData("git version 2.45.2 (Apple Git-154)", "2.45", false)]
    [InlineData("git version 2.100.0.windows.1", "2.100", false)]
    [InlineData("git version 3.0.0", "3.0", false)]
    [InlineData("git version desconhecida", null, false)]
    [InlineData("desconhecida", null, false)]
    public async Task Compara_so_maior_e_menor_e_nao_acusa_versao_ilegivel(string linha, string? numero, bool abaixo)
    {
        var versao = await Ler(RunnerFalso.Saida(0, linha + "\r\n"));

        versao.Numero?.ToString().Should().Be(numero);
        versao.AbaixoDaMinima.Should().Be(abaixo);
        (versao.ErroDoCherryPick is not null).Should().Be(abaixo);
    }

    [Fact]
    public async Task Git_ausente_ou_com_erro_mostra_que_nao_foi_encontrado_e_nao_bloqueia()
    {
        foreach (var saida in new[] { SaidaProcesso.NaoIniciou("sem git"), RunnerFalso.Saida(1, "git version 2.10.0") })
        {
            var versao = await Ler(saida);
            versao.Exibicao.Should().Be("git não encontrado");
            versao.AbaixoDaMinima.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Recusa_diz_a_versao_exigida_a_instalada_e_o_que_fazer()
    {
        var versao = await Ler(RunnerFalso.Saida(0, "git version 2.44.1.windows.1\n"));

        versao.Exibicao.Should().Be("git 2.44.1.windows.1");
        versao.ErroDoCherryPick!.ToString().Should().Be(
            "O cherry-pick exige Git 2.45 ou mais recente. Versão instalada: 2.44.1.windows.1. Atualize o Git for Windows e tente de novo.");
    }

    sealed class SshVazio : IAmbienteSsh
    {
        public Task<IReadOnlyDictionary<string, string?>> ObterAsync(CancellationToken cancelar = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(new Dictionary<string, string?>());
    }

    static Task<VersaoGit> Ler(SaidaProcesso saida) =>
        new InformacoesDoAmbiente(new GitExecutor(new RunnerFalso(_ => saida), new SshVazio()), new SshVazio()).VersaoDoGitAsync();
}
