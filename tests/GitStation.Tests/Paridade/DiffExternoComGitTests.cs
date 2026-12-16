using GitStation.Core.Configuracoes;
using GitStation.Core.Diff;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.Paridade;

/// <summary>Prova que o comando montado para o WinMerge funciona no git de verdade, com um "WinMerge" falso que só anota o que recebeu.</summary>
public sealed class DiffExternoComGitTests : NucleoGitBase
{
    [Fact]
    public async Task Mergetool_personalizado_recebe_os_lados_e_grava_o_resultado()
    {
        Escrever("README.md", "stash\n");
        Repo.Rodar("stash", "push");
        Repo.Commitar("README.md", "branch\n", "alteração na branch");
        Action aplicar = () => Repo.Rodar("stash", "apply");
        aplicar.Should().Throw<InvalidOperationException>();
        var falso = Path.Combine(Repo.Raiz, "Resolver conflito.cmd");
        File.WriteAllText(falso, "@echo off\r\ntype \"%~f1\" > \"%~f4\"\r\ntype \"%~f2\" >> \"%~f4\"\r\ntype \"%~f3\" >> \"%~f4\"\r\n");
        var opcoes = new ConfigDeCaminhos { ExecutavelDiff = falso, ArgumentosConflito = "{local} {base} {remote} {merged}" };
        var resultado = await GitExec.ExecutarBrutoAsync(FerramentaPersonalizada.Resolver(opcoes, Repo.Caminho).ComTimeout(TimeSpan.FromSeconds(25)));
        resultado.Sucesso.Should().BeTrue(resultado.TextoErro);
        File.ReadAllLines(Arquivo("README.md")).Should().Equal("branch", "exemplo", "stash");
        Repo.Rodar("ls-files", "-u").Should().BeEmpty();
        Repo.Rodar("stash", "list").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Personalizado_sem_argumentos_recebe_antes_e_depois_de_um_arquivo()
    {
        var anotacao = Path.Combine(Repo.Raiz, "argumentos.txt");
        var falso = Path.Combine(Repo.Raiz, "Meu diff.cmd");
        File.WriteAllText(falso, $"@echo off\r\necho %* > \"{anotacao}.log\"\r\ntype \"%~f1\" > \"{anotacao}\"\r\ntype \"%~f2\" >> \"{anotacao}\"\r\n");
        Escrever("README.md", "alterado\n");
        var comando = FerramentaPersonalizada.Comparar(new() { ExecutavelDiff = falso }, new(Repo.Caminho), "HEAD", null);
        var resultado = await GitExec.ExecutarBrutoAsync(comando);
        resultado.Sucesso.Should().BeTrue(resultado.TextoErro);
        File.ReadAllLines(anotacao).Should().Equal(["exemplo", "alterado"], File.ReadAllText(anotacao + ".log") + resultado.TextoErro);
    }

    [Fact]
    public async Task Personalizado_valida_executavel_e_argumentos_e_separa_o_resolvedor()
    {
        var config = new ConfiguracoesGerais { Git = new() { FerramentaDeDiff = FerramentasDeDiff.Personalizada } };
        config.Validar().Should().NotBeNull();
        var caminhos = new ConfigDeCaminhos { ExecutavelDiff = Environment.ProcessPath! };
        (config with { Caminhos = caminhos }).Validar().Should().BeNull();
        FerramentaPersonalizada.Validar(caminhos with { ArgumentosDiff = "--diff {left}" }).Should().NotBeNull();
        FerramentaPersonalizada.Validar(caminhos with { ArgumentosConflito = "{local} {remote}" }).Should().NotBeNull();
        var roteador = new RoteadorDeDiff(GitExec);
        var abertura = await roteador.DecidirAsync(new(Repo.Caminho), FerramentasDeDiff.Personalizada, null, null, caminhos);
        abertura.Valor.Should().BeOfType<AberturaDoDiff.DiffToolDoGit>();
        AberturaDoDiff Resolver(ConfigDeCaminhos c) => RoteadorDeDiff.DecidirConflito(Repo.Caminho,
            FerramentasDeDiff.Personalizada, null, null, c).Valor;
        Resolver(caminhos).Should().BeOfType<AberturaDoDiff.Interno>();
        var conflito = Resolver(caminhos with { ArgumentosConflito = "--merge {remote} {local} {base} {merged}" });
        var git = conflito.Should().BeOfType<AberturaDoDiff.DiffToolDoGit>().Which.Comando;
        git.Argumentos.Should().Contain("mergetool").And.Contain(a => a.Contains("\"$REMOTE\" \"$LOCAL\" \"$BASE\" \"$MERGED\""));
        FerramentaPersonalizada.Comando(@"C:\um d'iff\diff.exe", "--wait \"um argumento\" {left} {right}")
            .Should().Be("'C:/um d'\\''iff/diff.exe' '--wait' 'um argumento' \"$LOCAL\" \"$REMOTE\"");
    }

    [Fact]
    public async Task Difftool_chama_o_programa_com_as_duas_pastas_e_o_arquivo_alterado_aparece_na_direita()
    {
        var anotacao = Path.Combine(Repo.Raiz, "chamada.txt");
        var falso = Path.Combine(Repo.Raiz, "falso.cmd");
        File.WriteAllText(falso, "@echo off\r\necho %* > \"" + anotacao + "\"\r\n");
        Escrever("README.md", "alterado\n");

        var comando = Git.Em(Repo.Caminho).Config("difftool.gitstation-winmerge.cmd", FerramentasExternasDeDiff.ComandoDoWinMerge(falso))
            .Comando("difftool").Opcao("--dir-diff").Opcao("-y").Opcao("--tool=gitstation-winmerge").Argumento("HEAD");
        var saida = await GitExec.ExecutarBrutoAsync(comando);

        saida.Sucesso.Should().BeTrue(saida.TextoErro);
        File.Exists(anotacao).Should().BeTrue("o difftool deve ter chamado o programa");
        var chamada = File.ReadAllText(anotacao);
        chamada.Should().Contain("HEAD (commit atual)").And.Contain("Seus arquivos");
    }
}
