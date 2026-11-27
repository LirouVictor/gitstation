using GitStation.Core.Operacoes.Reset;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

public sealed class ResetTests : NucleoGitBase
{
    ResetEmProjeto Reset() => new(Projetos, Dialogos, Progresso, GitExec, Consultas);

    [Theory]
    [InlineData(ModoDeReset.Soft, true, true)]
    [InlineData(ModoDeReset.Mixed, false, true)]
    [InlineData(ModoDeReset.Hard, false, false)]
    public async Task Modos_movem_head_e_tratam_indice_e_arquivos(ModoDeReset modo, bool naStaging, bool arquivoPresente)
    {
        var destino = Repo.Rodar("rev-parse", "HEAD");
        Repo.Commitar("reset.txt", "alteração\n", "commit antes do reset");
        var anterior = Repo.Rodar("rev-parse", "HEAD");
        Escrever("reset.txt", "mudança local\n");
        var reset = Reset();
        var plano = await reset.PrepararAsync(Projeto, destino, modo);

        var item = Unico(await reset.ExecutarAsync(plano.Valor));

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(destino);
        (Repo.Rodar("diff", "--cached", "--name-only").Length > 0).Should().Be(naStaging);
        File.Exists(Arquivo("reset.txt")).Should().Be(arquivoPresente);
        if (arquivoPresente) File.ReadAllText(Arquivo("reset.txt")).Should().Be("mudança local\n");
        if (modo == ModoDeReset.Hard)
            Repo.Rodar("branch", "--points-at", anterior, "--format=%(refname:short)").Should().StartWith("backup/reset-");
    }

    [Fact]
    public async Task Reset_recusa_plano_se_head_mudar_depois_da_previa()
    {
        var reset = Reset();
        var plano = await reset.PrepararAsync(Projeto, "HEAD", ModoDeReset.Hard);
        Repo.Commitar("mudou.txt", "novo\n", "commit posterior à prévia");
        var anterior = Repo.Rodar("rev-parse", "HEAD");

        var item = Unico(await reset.ExecutarAsync(plano.Valor));

        item.Situacao.Should().Be(Situacao.Erro);
        Repo.Rodar("rev-parse", "HEAD").Should().Be(anterior);
        File.Exists(Arquivo("mudou.txt")).Should().BeTrue();
        Repo.Rodar("branch", "--list", "backup/reset-*").Should().BeEmpty();
    }
}
