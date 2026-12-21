using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

/// <summary>
/// O histórico guarda uma só instância de cada texto repetido (autor, e-mail, refs e o hash que volta como pai): com 27 mil
/// commits isso é a diferença de vários MB de memória.
/// </summary>
public sealed class TextosRepetidosDoHistoricoTests
{
    [Fact]
    public void Indice_preserva_unicode_pontuacao_e_ocorrencia_unica_por_commit()
    {
        CommitLinha Linha(string hash, string assunto) =>
            new(hash, "João", "joao@exemplo.com", assunto, "", DateTime.UnixEpoch);
        var indice = new IndiceCommits([
            Linha("abc1234567", "AÇÃO WMW-17 ação"),
            Linha("xyz7890123", "Ação WMW-18"),
        ]);
        Assert.Equal(new[] { 0, 1 }, indice.Buscar(new("ação joão")));
        Assert.Equal(new[] { 0 }, indice.Buscar(new("wmw-17")));
        Assert.Empty(indice.Buscar(new("wmw-19")));
    }

    [Fact]
    public void Indice_preserva_termos_dos_campos_separados_e_ignora_campo_ausente()
    {
        var indice = new IndiceCommits([
            new("abc1234567", "JOÃO", null!, "AÇÃO", "HEAD -> refs/heads/ação", DateTime.UnixEpoch),
            new("abc9876543", "Lia", "lia@exemplo.test", "Ação", "", DateTime.UnixEpoch),
        ]);

        Assert.Equal(new[] { 0, 1 }, indice.Buscar(new("aç")));
        Assert.Equal(new[] { 0 }, indice.Buscar(new("ação joão abc1234567")));
        Assert.Equal(new[] { 0 }, indice.Buscar(new("refs heads")));
        Assert.Equal(new[] { 1 }, indice.Buscar(new("exemplo")));
    }

    [Fact]
    public async Task Autor_email_e_pai_reaproveitam_a_mesma_instancia()
    {
        using var repo = RepositorioDescartavel.Criar();
        for (var i = 0; i < 4; i++) repo.Commitar($"a{i}.txt", $"{i}\n", $"commit {i}");

        var lidos = (await new LeitorDeHistorico(GitDeTeste.Criar()).LerAsync(repo.Caminho)).Valor;

        Assert.True(lidos.Count >= 4);
        for (var i = 0; i + 1 < lidos.Count; i++)
        {
            Assert.Same(lidos[i].Autor, lidos[i + 1].Autor);
            Assert.Same(lidos[i].Email, lidos[i + 1].Email);
            Assert.Same(lidos[i].AutorTexto, lidos[i + 1].AutorTexto);
        }
        var porHash = lidos.ToDictionary(c => c.Hash, StringComparer.Ordinal);
        var comPai = lidos.Where(c => c.Pais.Count > 0).ToList();
        Assert.True(comPai.Count >= 3);
        foreach (var commit in comPai) Assert.Same(porHash[commit.Pais[0]].Hash, commit.Pais[0]);
        Assert.Equal($"{lidos[0].Autor} {lidos[0].Email}".ToLowerInvariant(), lidos[0].AutorTexto);
        Assert.Equal(lidos[0].Hash[..9], lidos[0].Curto);
    }

    [Theory]
    [InlineData("commit", true)]
    [InlineData("COMMIT", true)]
    [InlineData("exemplo.com", true)]
    [InlineData("release-7", true)]
    [InlineData("abc123", true)]
    [InlineData("nada-disso", false)]
    public void Contem_procura_nos_campos_como_o_texto_em_minusculas(string trecho, bool esperado)
    {
        var commit = new CommitLinha("abc1234567", "Ana Souza", "ana@exemplo.com.br", "Commit de Teste", "origin/release-7", DateTime.Now);
        var minusculo = trecho.ToLowerInvariant();

        Assert.Equal(esperado, commit.Contem(minusculo));
        Assert.Equal(commit.Texto.Contains(minusculo, StringComparison.Ordinal), commit.Contem(minusculo));
    }

    [Theory]
    [InlineData("ς", "σ", false)]
    [InlineData("K", "k", true)]
    [InlineData("AÇÃO", "ação", true)]
    public void Contem_preserva_a_busca_por_texto_em_minusculas_unicode(string assunto, string trecho, bool esperado)
    {
        var commit = new CommitLinha("abc1234567", "Ana", "ana@exemplo.com.br", assunto, "", DateTime.UnixEpoch);
        Assert.Equal(esperado, commit.Texto.Contains(trecho, StringComparison.Ordinal));
        Assert.Equal(esperado, commit.Contem(trecho));
    }
}
