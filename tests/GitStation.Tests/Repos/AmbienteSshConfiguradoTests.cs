using GitStation.Core.Configuracoes;

namespace GitStation.Tests.Repos;

public sealed class AmbienteSshConfiguradoTests
{
    [Fact]
    public void Modo_do_git_preserva_a_configuracao_existente() =>
        AmbienteSshConfigurado.Criar(new ConfigDeSsh()).Should().BeEmpty();

    [Fact]
    public void Modo_openssh_usa_a_variante_correta_e_nao_pede_senha() =>
        AmbienteSshConfigurado.Criar(new ConfigDeSsh { Cliente = ClienteSsh.OpenSsh })
            .Should().Contain("GIT_SSH_VARIANT", "ssh").And
            .ContainKey("GIT_SSH_COMMAND").WhoseValue.Should().EndWith(" -o BatchMode=yes");

    [Fact]
    public void Plink_recebe_o_caminho_da_chave_com_aspas_de_shell()
    {
        var env = AmbienteSshConfigurado.Criar(new ConfigDeSsh
        {
            Cliente = ClienteSsh.Plink,
            ExecutavelPlink = @"C:\Program Files\PuTTY\plink.exe",
            ChavePpk = @"C:\Chaves\Victor's key.ppk",
        });

        env.Should().Contain("GIT_SSH_VARIANT", "plink");
        env["GIT_SSH_COMMAND"].Should().Be("'C:/Program Files/PuTTY/plink.exe' -batch -i 'C:/Chaves/Victor'\\''s key.ppk'");
    }
}
