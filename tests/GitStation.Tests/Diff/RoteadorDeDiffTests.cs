using GitStation.Core.Configuracoes;

namespace GitStation.Tests.Diff;

public sealed class RoteadorDeDiffTests : IDisposable
{
    const string Tortoise = @"C:\ferramentas\TortoiseGitProc.exe";
    const string WinMerge = @"C:\ferramentas\WinMergeU.exe";
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly RoteadorDeDiff _roteador = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    Task<Resultado<AberturaDoDiff>> Decidir(AlvoDoDiff alvo, string ferramenta) =>
        _roteador.DecidirAsync(alvo, ferramenta, Tortoise, WinMerge);

    string Hash() => _repo.Rodar("rev-parse", "HEAD").Trim();

    [Fact]
    public async Task Interno_configurado_abre_sempre_o_interno()
    {
        _repo.Commitar("a.txt", "um\n", "base");
        (await Decidir(new(_repo.Caminho, Revisoes: new(Hash())), FerramentasDeDiff.Interno)).Valor.Should().BeOfType<AberturaDoDiff.Interno>();
    }

    [Fact]
    public async Task Tortoise_no_intervalo_de_dois_commits_parte_do_pai_do_mais_antigo()
    {
        _repo.Commitar("a.txt", "um\n", "mais antigo");
        var antigo = Hash();
        _repo.Commitar("b.txt", "dois\n", "filho");
        var novo = Hash();

        var abertura = (await Decidir(new(_repo.Caminho, Revisoes: new(novo, antigo, IncluirAntes: true)), FerramentasDeDiff.Tortoise)).Valor;
        abertura.Should().Be(new AberturaDoDiff.Programa(Tortoise,
            $"/command:showcompare /path:\"{_repo.Caminho.TrimEnd('\\')}\" /revision1:{antigo}^1 /revision2:{novo}"));

        var raiz = _repo.Rodar("rev-list", "--max-parents=0", "HEAD").Trim();
        (await Decidir(new(_repo.Caminho, Revisoes: new(novo, raiz, IncluirAntes: true)), FerramentasDeDiff.Tortoise)).Valor
            .Should().BeOfType<AberturaDoDiff.Interno>("a partir do commit raiz não há pai para a ferramenta");
    }

    [Fact]
    public async Task Tortoise_compara_o_commit_com_o_pai_e_o_arquivo_com_as_duas_revisoes()
    {
        _repo.Commitar("a.txt", "um\n", "base");
        _repo.Commitar("a.txt", "dois\n", "segundo");
        var hash = Hash();

        var commit = (await Decidir(new(_repo.Caminho, Revisoes: new(hash)), FerramentasDeDiff.Tortoise)).Valor;
        commit.Should().Be(new AberturaDoDiff.Programa(Tortoise,
            $"/command:showcompare /path:\"{_repo.Caminho.TrimEnd('\\')}\" /revision1:{hash}^1 /revision2:{hash}"));

        var arquivo = (await Decidir(new(_repo.Caminho, "a.txt", new(hash)), FerramentasDeDiff.Tortoise)).Valor;
        arquivo.Should().Be(new AberturaDoDiff.Programa(Tortoise,
            $"/command:diff /path:\"{Path.Combine(_repo.Caminho.TrimEnd('\\'), "a.txt")}\" /startrev:{hash}^1 /endrev:{hash}"));
    }

    [Fact]
    public async Task Tortoise_abre_arquivo_local_contra_o_head()
    {
        _repo.Commitar("pasta/a.txt", "um\n", "base");
        File.WriteAllText(Path.Combine(_repo.Caminho, "pasta", "a.txt"), "dois\n");
        var abertura = (await Decidir(new(_repo.Caminho, "pasta/a.txt"), FerramentasDeDiff.Tortoise)).Valor;
        abertura.Should().Be(new AberturaDoDiff.Programa(Tortoise,
            $"/command:diff /path:\"{Path.Combine(_repo.Caminho.TrimEnd('\\'), "pasta", "a.txt")}\""));
    }

    [Theory]
    [InlineData(FerramentasDeDiff.Tortoise)]
    [InlineData(FerramentasDeDiff.WinMerge)]
    public async Task Commit_raiz_e_arquivo_fora_do_git_ficam_no_interno(string ferramenta)
    {
        _repo.Commitar("a.txt", "um\n", "base");
        File.WriteAllText(Path.Combine(_repo.Caminho, "novo.txt"), "novo\n");
        var raiz = _repo.Rodar("rev-list", "--max-parents=0", "HEAD").Trim();
        (await Decidir(new(_repo.Caminho, Revisoes: new(raiz)), ferramenta)).Valor.Should().BeOfType<AberturaDoDiff.Interno>();
        (await Decidir(new(_repo.Caminho, "novo.txt"), ferramenta)).Valor.Should().BeOfType<AberturaDoDiff.Interno>();
    }

    [Fact]
    public async Task WinMerge_compara_revisoes_so_leitura_com_os_caminhos_depois_do_separador()
    {
        _repo.Commitar("a.txt", "um\n", "base");
        _repo.Commitar("a.txt", "dois\n", "segundo");
        var hash = Hash();
        var abertura = (await Decidir(new(_repo.Caminho, "a.txt", new(hash)), FerramentasDeDiff.WinMerge)).Valor;
        var comando = abertura.Should().BeOfType<AberturaDoDiff.DiffToolDoGit>().Subject.Comando.Argumentos;
        comando.Should().ContainInOrder("difftool", "-y", "--tool=gitstation-winmerge", "--end-of-options", hash + "^1", hash, "--", "a.txt");
        comando.Should().NotContain("--dir-diff");
        comando[1].Should().Contain("-wl -wr").And.Contain($"-dl \"{hash[..9]}^1\"").And.Contain($"-dr \"{hash[..9]}\"");
    }

    [Fact]
    public async Task WinMerge_local_compara_a_pasta_com_o_head_e_deixa_a_direita_editavel()
    {
        _repo.Commitar("a.txt", "um\n", "base");
        var abertura = (await Decidir(new(_repo.Caminho), FerramentasDeDiff.WinMerge)).Valor;
        var comando = abertura.Should().BeOfType<AberturaDoDiff.DiffToolDoGit>().Subject.Comando.Argumentos;
        comando.Should().ContainInOrder("difftool", "--dir-diff", "-y", "--end-of-options", "HEAD");
        comando[1].Should().NotContain("-wr");
    }

    [Theory]
    [InlineData("--output=x")]
    [InlineData("abc\" /path:c:\\")]
    [InlineData("a b")]
    public async Task Recusa_revisao_que_viraria_argumento_da_ferramenta(string revisao)
    {
        _repo.Commitar("a.txt", "um\n", "base");
        (await Decidir(new(_repo.Caminho, Revisoes: new(revisao)), FerramentasDeDiff.Tortoise)).EhOk.Should().BeFalse();
    }

    [Fact]
    public void Conflito_com_tortoise_abre_a_janela_de_resolver_do_repositorio()
    {
        var abertura = RoteadorDeDiff.DecidirConflito(@"C:\repo\", FerramentasDeDiff.Tortoise, Tortoise, null).Valor;
        abertura.Should().Be(new AberturaDoDiff.Programa(Tortoise, "/command:resolve /path:\"C:\\repo\""));
    }

    [Fact]
    public void Conflito_com_winmerge_usa_mergetool_em_tres_vias_sem_backup()
    {
        var abertura = RoteadorDeDiff.DecidirConflito(@"C:\repo", FerramentasDeDiff.WinMerge, null, WinMerge).Valor;
        var argumentos = abertura.Should().BeOfType<AberturaDoDiff.DiffToolDoGit>().Subject.Comando.Argumentos;
        argumentos.Should().ContainInOrder("mergetool", "-y", "--tool=gitstation-winmerge");
        argumentos.Should().Contain("mergetool.gitstation-winmerge.trustExitCode=false").And.Contain("mergetool.keepBackup=false");
        argumentos.Single(a => a.StartsWith("mergetool.gitstation-winmerge.cmd=", StringComparison.Ordinal))
            .Should().Contain("-o \"$MERGED\" \"$LOCAL\" \"$BASE\" \"$REMOTE\"");
    }

    [Fact]
    public void Conflito_com_interno_ou_sem_ferramenta_instalada()
    {
        RoteadorDeDiff.DecidirConflito(@"C:\repo", FerramentasDeDiff.Interno, null, null).Valor.Should().BeOfType<AberturaDoDiff.Interno>();
        RoteadorDeDiff.DecidirConflito(@"C:\repo", FerramentasDeDiff.WinMerge, Tortoise, null).Erro.Causa.Should().Be("WinMerge não encontrado");
    }

    [Fact]
    public async Task Ferramenta_nao_encontrada_explica_o_que_fazer()
    {
        var resultado = await _roteador.DecidirAsync(new(_repo.Caminho), FerramentasDeDiff.Tortoise, null, null);
        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Be("TortoiseGit não encontrado");
    }
}
