using GitStation.Core.Historico;

namespace GitStation.Tests.NucleoGit;

public sealed class BuscaDeAlteracoesTests : NucleoGitBase
{
    BuscaDeAlteracoes Busca => new(GitExec);

    [Fact]
    public async Task Cruza_nome_do_arquivo_e_texto_na_mesma_alteracao()
    {
        Repo.Commitar("src/PedidoService.java", "int CalculaVerba() {\n  return 1;\n}\n", "Adiciona método");
        Repo.Commitar("src/PedidoService.java", "int CalculaVerba() {\n  return 2;\n}\n", "Só muda o corpo");
        Repo.Commitar("src/Outro.java", "CalculaVerba();\n", "Uso em outro arquivo");
        Repo.Commitar("src/PedidoService.java", "int CalculaVerba(int x) {\n  return 2;\n}\n", "Altera assinatura");
        Repo.Commitar("src/PedidoService.java", "int Total(int x) {\n  return 2;\n}\n", "Remove nome antigo");

        var itens = await BuscarAsync(new("pedidoservice", "calculaverba", null));
        itens.Select(i => i.Assunto).Should().Equal("Remove nome antigo", "Altera assinatura", "Adiciona método");
        itens.Should().OnlyContain(i => i.Caminho == "src/PedidoService.java");
    }

    [Fact]
    public async Task Caminho_especifico_omite_homonimo_e_nome_com_colchetes_e_literal()
    {
        Repo.Commitar("motor/Pedido[2].java", "xyz", "Serviço do motor");
        Repo.Commitar("ui/Pedido[2].java", "xyz", "Serviço da UI");
        Repo.Commitar("motor/Pedido2.java", "xyz", "Outro nome");

        (await BuscarAsync(new("motor\\Pedido[2].java", "", null))).Select(i => i.Assunto).Should().Equal("Serviço do motor");
        (await BuscarAsync(new("Pedido[2].java", "", null))).Select(i => i.Assunto).Should().Equal("Serviço da UI", "Serviço do motor");
    }

    [Fact]
    public async Task Busca_so_por_texto_devolve_apenas_os_arquivos_correspondentes_e_ignora_metacaracteres()
    {
        Repo.Commitar("a b.cs", "Calc(1 + x)?\n", "Texto literal");
        Escrever("a b.cs", "Calc(1 + x)?\nCalc(1 + x)?\n");
        Escrever("nao-corresponde.cs", "Calc1 xxx\n");
        Repo.Rodar("add", ".");
        Repo.Rodar("commit", "-m", "Altera dois arquivos");

        var itens = await BuscarAsync(new("", "Calc(1 + x)?", null));
        itens.Select(i => (i.Assunto, i.Caminho)).Should().Equal(
            ("Altera dois arquivos", "a b.cs"), ("Texto literal", "a b.cs"));
    }

    [Fact]
    public async Task Padrao_consulta_so_head_e_escopo_ampliado_inclui_outras_referencias()
    {
        Repo.Rodar("switch", "-c", "outra-branch");
        Repo.Commitar("fora.txt", "revisao-alternativa", "Só na outra branch");
        Repo.Rodar("switch", "main");
        (await BuscarAsync(new("fora.txt", "", null))).Should().BeEmpty();
        (await BuscarAsync(new("fora.txt", "", null, TodasReferencias: true))).Should().ContainSingle().Which.Assunto.Should().Be("Só na outra branch");
    }

    [Fact]
    public async Task Busca_pelo_nome_anterior_encontra_o_commit_que_moveu_o_arquivo()
    {
        Repo.Commitar("antigo.cs", "classe", "Cria arquivo");
        Repo.Rodar("mv", "--", "antigo.cs", "novo.cs");
        Repo.Rodar("commit", "-m", "Renomeia arquivo");
        (await BuscarAsync(new("antigo.cs", "", null))).Select(i => i.Assunto).Should().Equal("Renomeia arquivo", "Cria arquivo");
    }

    [Fact]
    public async Task Periodo_e_cancelamento_sao_respeitados()
    {
        Repo.Commitar("alvo.txt", "termo", "Commit existente");
        (await BuscarAsync(new("alvo.txt", "", DateTimeOffset.UtcNow.AddDays(1)))).Should().BeEmpty();
        (await BuscarAsync(new("alvo.txt", "", DateTimeOffset.UtcNow.AddDays(-1)))).Should().ContainSingle();
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();
        var buscar = () => Busca.BuscarAsync(Repo.Caminho, new("alvo.txt", "termo", null), cancelado.Token);
        await buscar.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("alvo.txt", "uma\nlinha")]
    [InlineData("alvo\0.txt", "")]
    public async Task Filtro_sem_conteudo_ou_com_separadores_invalidos_e_recusado(string arquivo, string texto)
    {
        (await Busca.BuscarAsync(Repo.Caminho, new(arquivo, texto, null))).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Consulta_em_lote_reporta_falha_sem_perder_acertos_e_deduplica_projetos()
    {
        Repo.Commitar("src/alvo.txt", "chave", "Acerto");
        var outro = Projeto with { Nome = "Inacessível", Caminho = Path.Combine(Repo.Raiz, "nao-existe") };
        var recebidos = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        await Busca.BuscarProjetosAsync([Projeto, outro, Projeto], new("alvo.txt", "", null), (projeto, resultado) =>
        {
            recebidos.TryAdd(projeto.Nome, resultado.EhOk).Should().BeTrue();
            if (resultado.EhOk) resultado.Valor.Itens.Should().ContainSingle();
            return Task.CompletedTask;
        }, default);
        recebidos.Should().HaveCount(2).And.Contain(Projeto.Nome, true).And.Contain(outro.Nome, false);
    }

    [Theory]
    [InlineData(100, 100, false)]
    [InlineData(101, 100, true)]
    public void Distingue_o_limite_de_resultados_da_busca_completa(int commits, int esperados, bool truncada)
    {
        var resposta = string.Concat(Enumerable.Range(1, commits).Select(i => $"\0hash{i}\0{1000 + i}\0Assunto\0\narquivo.txt\0"));
        var resultado = BuscaDeAlteracoes.Interpretar(resposta);
        resultado.Itens.Should().HaveCount(esperados);
        resultado.Truncada.Should().Be(truncada);
    }

    async Task<IReadOnlyList<AlteracaoEncontrada>> BuscarAsync(FiltroDeAlteracoes filtro)
    {
        var resposta = await Busca.BuscarAsync(Repo.Caminho, filtro);
        resposta.EhOk.Should().BeTrue(resposta.ToString());
        return resposta.Valor.Itens;
    }
}
