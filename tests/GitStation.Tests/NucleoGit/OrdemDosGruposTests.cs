namespace GitStation.Tests.NucleoGit;

/// <summary>Ordem dos grupos: <see cref="CatalogoDeProjetos.MoverGrupo"/> e a gravação dela em <c>projetos.json</c>.</summary>
public sealed class OrdemDosGruposTests : IDisposable
{
    readonly string _raiz = Path.Combine(Path.GetTempPath(), "og" + Guid.NewGuid().ToString("N")[..6]);

    public OrdemDosGruposTests() => Directory.CreateDirectory(_raiz);

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    static CatalogoDeProjetos Catalogo() => new()
    {
        Grupos = [new GrupoDeProjetos("a", "A"), new GrupoDeProjetos("b", "B"), new GrupoDeProjetos("c", "C"), new GrupoDeProjetos("d", "D")],
    };

    static string[] Ordem(CatalogoDeProjetos catalogo) => [.. catalogo.Grupos.Select(g => g.Id)];

    [Theory]
    [InlineData("c", 1, "a,c,b,d")] // para cima
    [InlineData("b", 2, "a,c,b,d")] // para baixo
    [InlineData("d", 0, "d,a,b,c")] // para o começo
    [InlineData("a", 3, "b,c,d,a")] // para o fim
    public void Mover_leva_o_grupo_para_a_posicao(string id, int posicao, string esperado) =>
        Ordem(Catalogo().MoverGrupo(id, posicao)).Should().Equal(esperado.Split(','));

    [Theory]
    [InlineData("x", 1)] // grupo que não existe
    [InlineData("b", -1)] // antes do começo
    [InlineData("b", 4)] // depois do fim
    [InlineData("b", 1)] // onde já está
    public void Grupo_inexistente_ou_posicao_fora_da_lista_nao_muda_nada(string id, int posicao)
    {
        var catalogo = Catalogo();
        catalogo.MoverGrupo(id, posicao).Should().BeSameAs(catalogo);
    }

    [Fact]
    public void Mover_preserva_os_dados_do_grupo()
    {
        var catalogo = Catalogo() with
        {
            Grupos = [new GrupoDeProjetos("a", "A") { Padroes = ["web*"], Cor = "#112233" }, new GrupoDeProjetos("b", "B")],
        };
        catalogo.MoverGrupo("a", 1).Grupos[1].Should().Be(catalogo.Grupos[0]);
    }

    [Fact]
    public void A_ordem_nova_fica_gravada_no_projetos_json()
    {
        var pasta = new PastaDeDados(Path.Combine(_raiz, "dados"));
        new Armazenamento<CatalogoDeProjetos>(pasta, "projetos").Salvar(Catalogo() with { Raiz = Path.Combine(_raiz, "raiz") });
        var config = new ConfiguracaoDeProjetos(pasta);
        var avisos = 0;
        config.Alterado += (_, _) => avisos++;

        config.Salvar(config.Catalogo.MoverGrupo("d", 0)).EhOk.Should().BeTrue();

        avisos.Should().Be(1, "a lateral e a grade se refazem pelo aviso de alteração");
        Ordem(config.Catalogo).Should().Equal("d", "a", "b", "c");
        Ordem(new ConfiguracaoDeProjetos(pasta).Catalogo).Should().Equal("d", "a", "b", "c");
    }
}
