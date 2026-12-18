using System.Text;

namespace GitStation.Tests.Diff;

public sealed class ServicoDiffTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly ServicoDiff _servico = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    void Gravar(string arquivo, byte[] bytes) => File.WriteAllBytes(Path.Combine(_repo.Caminho, arquivo), bytes);

    void Gravar(string arquivo, string texto) => Gravar(arquivo, Encoding.UTF8.GetBytes(texto));

    [Fact]
    public async Task Consulta_local_lista_o_mesmo_arquivo_sem_calcular_assinatura()
    {
        _repo.Commitar("a.txt", "antes\n", "base");
        Gravar("a.txt", "depois\n");
        var padrao = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.Todas)).Valor.Single();
        var consulta = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.Todas, incluirAssinaturas: false)).Valor.Single();
        padrao.Assinatura.Should().NotBeNullOrEmpty();
        consulta.Should().Be(padrao with { Assinatura = null });
    }

    [Fact]
    public async Task Contagens_locais_acompanham_escopo_e_incluem_novos()
    {
        _repo.Commitar("a.txt", "base\nfixa\n", "base");
        Gravar("a.txt", "nova\nfixa\n");
        _repo.Rodar("add", "--", "a.txt");
        Gravar("a.txt", "nova\nfixa\nextra\n");
        Gravar("novo.txt", "uma\r\nduas");
        Gravar("binario.dat", [0, 1, 2]);

        var todas = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.Todas)).Valor;
        var staging = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.Staging)).Valor;
        var trabalho = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.AreaDeTrabalho)).Valor;
        var commit = await _servico.ListarPreviaDeCommitAsync(_repo.Caminho, default);

        todas.Single(a => a.Caminho == "a.txt").Linhas.Should().Be(new ContagemDeLinhas(2, 1));
        todas.Single(a => a.Caminho == "novo.txt").Linhas.Should().Be(new ContagemDeLinhas(2, 0));
        todas.Single(a => a.Caminho == "binario.dat").Linhas.Should().BeNull();
        staging.Single().Linhas.Should().Be(new ContagemDeLinhas(1, 1));
        trabalho.Single(a => a.Caminho == "a.txt").Linhas.Should().Be(new ContagemDeLinhas(1, 0));
        commit.Single(a => a.Caminho == "a.txt").LinhasEmStaging.Should().Be(new ContagemDeLinhas(1, 1));
    }

    [Fact]
    public async Task Contagens_de_commit_e_stash_incluem_arquivos_adicionados()
    {
        _repo.Commitar("novo.txt", "uma\nduas", "novo");
        var commit = (await _servico.ListarRevisoesAsync(_repo.Caminho, new("HEAD"))).Valor;
        commit.Single().Linhas.Should().Be(new ContagemDeLinhas(2, 0));

        Gravar("fora.txt", "uma\nduas\ntres\n");
        _repo.Rodar("stash", "push", "-u");
        var stash = (await _servico.ListarRevisoesAsync(_repo.Caminho, new("stash@{0}", Stash: true))).Valor;
        stash.Single().Linhas.Should().Be(new ContagemDeLinhas(3, 0));
    }

    [Fact]
    public async Task Aplica_retira_e_descarta_so_a_linha_selecionada()
    {
        _repo.Commitar("a.txt", "um\ndois\ntres\n", "base");
        Gravar("a.txt", "UM\ndois\nTRES\n");
        var linhas = new HashSet<int> { 1 };
        foreach (var acao in new[] { AcaoTrecho.Adicionar, AcaoTrecho.Retirar, AcaoTrecho.Descartar })
        {
            var arquivo = await Status("a.txt");
            var escopo = acao == AcaoTrecho.Retirar ? EscopoDoDiff.Staging : EscopoDoDiff.AreaDeTrabalho;
            var modelo = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, escopo)).Valor;
            var resultado = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, modelo, acao, linhas, linhas);
            resultado.EhOk.Should().BeTrue(resultado.EhOk ? "" : resultado.Erro.ToString());
            var indice = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.Staging)).Valor.Dir;
            indice.Should().Equal(acao == AcaoTrecho.Adicionar ? "UM" : "um", "dois", "tres");
        }
        File.ReadAllLines(Path.Combine(_repo.Caminho, "a.txt")).Should().Equal("um", "dois", "TRES");
    }

    [Fact]
    public async Task Edicao_preserva_BOM_e_recusa_uma_previa_desatualizada()
    {
        byte[] original = [0xef, 0xbb, 0xbf, 97, 13, 10];
        Gravar("a.txt", original);
        var previa = ArquivoTexto.De(original);
        var salvo = await EdicaoDaPasta.SalvarAsync(_repo.Caminho, "a.txt", previa, "b\r\n");
        salvo.EhOk.Should().BeTrue();
        (await EdicaoDaPasta.SalvarAsync(_repo.Caminho, "a.txt", previa, "x")).EhOk.Should().BeFalse();
        File.ReadAllBytes(Path.Combine(_repo.Caminho, "a.txt")).Should().Equal(0xef, 0xbb, 0xbf, 98, 13, 10);
    }

    [Fact]
    public async Task Patch_copiado_e_aceito_pelo_git_com_acento_e_sem_quebra_final()
    {
        _repo.Commitar("ação.txt", "a\nb\n", "base");
        Gravar("ação.txt", "a\nB");
        var arquivo = await Status("ação.txt");
        var patch = PatchDoArquivo.Criar(arquivo, await Diff("ação.txt"));
        var args = Git.Em(_repo.Caminho).Comando("apply").Opcao("--cached").ComEntrada(Encoding.UTF8.GetBytes(patch));
        (await GitDeTeste.Criar().ExecutarAsync(args)).EhOk.Should().BeTrue();
    }

    [Fact]
    public async Task Diff_local_fixa_o_commit_do_lado_esquerdo_e_deixa_o_indice_e_o_arquivo_local_sem_revisao()
    {
        _repo.Rodar("config", "core.autocrlf", "true");
        _repo.Commitar("a.txt", "primeira\r\n", "origem da linha");
        var head = _repo.Rodar("rev-parse", "HEAD");
        Gravar("a.txt", "editada\r\n");
        _repo.Rodar("add", "--", "a.txt");
        Gravar("a.txt", "local\r\n");
        var arquivo = await Status("a.txt");
        var todas = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.Todas)).Valor;
        var staging = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.Staging)).Valor;
        var trabalho = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.AreaDeTrabalho)).Valor;
        _repo.Commitar("a.txt", "outro commit\r\n", "HEAD avançou");

        (todas.RevisaoEsquerda, todas.RevisaoDireita).Should().Be((head, null));
        (staging.RevisaoEsquerda, staging.RevisaoDireita).Should().Be((head, null));
        (trabalho.RevisaoEsquerda, trabalho.RevisaoDireita).Should().Be((null, null));
        (await _servico.LinhasLocaisCorrespondemAoCommitAsync(_repo.Caminho, head, "a.txt", todas.Esquerda!)).Should().BeTrue();
        (await _servico.LinhasLocaisCorrespondemAoCommitAsync(_repo.Caminho, head, "a.txt", trabalho.Esquerda!)).Should().BeFalse();
    }

    [Theory]
    [InlineData(AcaoTrecho.Adicionar)]
    [InlineData(AcaoTrecho.Retirar)]
    [InlineData(AcaoTrecho.Descartar)]
    public async Task Selecionar_linha_do_meio_preserva_ordem_do_bloco(AcaoTrecho acao)
    {
        _repo.Commitar("a.txt", "a\nb\nc", "base");
        Gravar("a.txt", "A\nB\nC");
        var escopo = EscopoDoDiff.AreaDeTrabalho;
        if (acao == AcaoTrecho.Retirar)
        {
            _repo.Rodar("add", "--", "a.txt");
            escopo = EscopoDoDiff.Staging;
        }
        var arquivo = await Status("a.txt");
        var modelo = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, escopo)).Valor;
        var linhas = new HashSet<int> { 2 };
        var resultado = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, modelo, acao, linhas, linhas);
        resultado.EhOk.Should().BeTrue(resultado.EhOk ? "" : resultado.Erro.ToString());
        var lado = acao == AcaoTrecho.Descartar ? EscopoDoDiff.AreaDeTrabalho : EscopoDoDiff.Staging;
        var atual = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, lado)).Valor.Direita!;
        EdicaoDaPasta.Texto(atual).Should().Be(acao == AcaoTrecho.Adicionar ? "a\nB\nc" : "A\nb\nC");
    }

    [Fact]
    public async Task Patch_local_copiado_aplica_no_indice_quando_checkout_usa_CRLF()
    {
        _repo.Rodar("config", "core.autocrlf", "true");
        _repo.Commitar("arquivo.txt", "a\r\nb\r\n", "base");
        Gravar("arquivo.txt", "a\r\nB\r\n");
        var arquivo = await Status("arquivo.txt");
        var modelo = await Diff("arquivo.txt");
        var patch = await _servico.ObterPatchAsync(_repo.Caminho, arquivo, modelo, EscopoDoDiff.Todas);
        var args = Git.Em(_repo.Caminho).Comando("apply").Opcao("--cached").ComEntrada(Encoding.UTF8.GetBytes(patch.Valor));
        (await GitDeTeste.Criar().ExecutarAsync(args)).EhOk.Should().BeTrue();
        var indice = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.Staging)).Valor;
        indice.Dir.Should().Equal("a", "B");
    }

    [Fact]
    public async Task Descarte_recusa_mudanca_de_branch_mesmo_com_arquivo_identico()
    {
        _repo.Commitar("a.txt", "antes\n", "base");
        Gravar("a.txt", "depois\n");
        var arquivo = await Status("a.txt");
        var modelo = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.AreaDeTrabalho)).Valor;
        _repo.Rodar("checkout", "-b", "outra");
        var linhas = new HashSet<int> { 1 };
        var resultado = await _servico.AplicarTrechoAsync(_repo.Caminho, arquivo, modelo, AcaoTrecho.Descartar, linhas, linhas);
        resultado.EhOk.Should().BeFalse();
        File.ReadAllText(Path.Combine(_repo.Caminho, "a.txt")).Should().Be("depois\n");
    }

    [Fact]
    public async Task Copiar_patch_recusa_conteudo_diferente_da_previa()
    {
        _repo.Commitar("a.txt", "antes", "base");
        Gravar("a.txt", "primeira edição");
        var arquivo = await Status("a.txt");
        var modelo = await Diff("a.txt");
        Gravar("a.txt", "outra edição");
        (await _servico.ObterPatchAsync(_repo.Caminho, arquivo, modelo, EscopoDoDiff.Todas)).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Descarte_recusa_outra_edicao_com_o_mesmo_status()
    {
        _repo.Commitar("alvo.txt", "base", "base");
        Gravar("alvo.txt", "prévia");
        var previa = await Status("alvo.txt");
        Gravar("alvo.txt", "edição posterior");
        (await _servico.DescartarAsync(_repo.Caminho, previa)).EhOk.Should().BeFalse();
        File.ReadAllText(Path.Combine(_repo.Caminho, "alvo.txt")).Should().Be("edição posterior");
    }

    async Task<ArquivoAlterado> Status(string caminho) =>
        (await _servico.ListarAsync(_repo.Caminho)).Valor.Single(a => a.Caminho == caminho);

    async Task<ModeloDiff> Diff(string caminho) => (await _servico.MontarAsync(_repo.Caminho, await Status(caminho))).Valor;

    [Fact]
    public async Task Status_real_vira_lista_com_renomeado_novo_excluido_e_acento()
    {
        _repo.Commitar("velho.txt", "um\ndois\ntres\nquatro\ncinco\n", "base");
        _repo.Commitar("apagar.txt", "x\ny\n", "base2");
        _repo.Rodar("mv", "velho.txt", "renomeado.txt");
        File.Delete(Path.Combine(_repo.Caminho, "apagar.txt"));
        Gravar("ação.txt", "novo\n");

        var lista = (await _servico.ListarAsync(_repo.Caminho)).Valor;

        lista.Should().Contain(a => a.Tipo == TipoAlteracao.Renomeado && a.Antigo == "velho.txt");
        lista.Should().Contain(a => a.Tipo == TipoAlteracao.Novo && a.Caminho == "ação.txt");
        lista.Should().Contain(a => a.Tipo == TipoAlteracao.Excluido && a.Caminho == "apagar.txt");
    }

    [Fact]
    public async Task Arquivo_novo_aparece_todo_a_direita_e_excluido_todo_a_esquerda()
    {
        _repo.Commitar("apagar.txt", "x\ny\n", "base");
        File.Delete(Path.Combine(_repo.Caminho, "apagar.txt"));
        Gravar("fora.txt", "novo 1\nnovo 2\n");

        var novo = await Diff("fora.txt");
        var excluido = await Diff("apagar.txt");

        novo.Novo.Should().BeTrue();
        novo.Dir.Should().HaveCount(2);
        excluido.Excluido.Should().BeTrue();
        excluido.Esq.Should().HaveCount(2);
    }

    [Fact]
    public async Task Renomeado_compara_com_o_nome_antigo_no_head()
    {
        _repo.Commitar("velho.txt", "um\ndois\ntres\nquatro\ncinco\n", "base");
        _repo.Rodar("mv", "velho.txt", "renomeado.txt");
        Gravar("renomeado.txt", "um\ndois\nTRES\nquatro\ncinco\n");
        _repo.Rodar("add", "--", "renomeado.txt");

        var m = await Diff("renomeado.txt");

        m.Segmentos.Count(s => !s.Igual).Should().Be(1);
        m.Esq.Should().HaveCount(5);
        m.Dir.Should().HaveCount(5);
    }

    [Fact]
    public async Task Binario_nao_vira_texto()
    {
        _repo.Commitar("base.txt", "x\n", "base");
        Gravar("img.bin", [1, 2, 0, 3]);
        _repo.Rodar("add", "--", "img.bin");
        _repo.Rodar("commit", "-m", "bin");
        Gravar("img.bin", [1, 2, 0, 4]);

        (await Diff("img.bin")).Motivo.Should().Be(SemTexto.Binario);
    }

    [Fact]
    public async Task Com_autocrlf_o_head_vem_como_um_checkout_gravaria_e_nao_acusa_fim_de_linha()
    {
        _repo.Rodar("config", "core.autocrlf", "true");
        Gravar("a.txt", "um\r\ndois\r\n");
        _repo.Rodar("add", "--", "a.txt");
        _repo.Rodar("commit", "-m", "base");
        Gravar("a.txt", "um\r\nDOIS\r\n");

        var m = await Diff("a.txt");

        m.SoFimDeLinha.Should().Be(0);
        m.Segmentos.Count(s => !s.Igual).Should().Be(1);
    }

    [Fact]
    public async Task Arquivo_em_1252_e_lido_com_acento()
    {
        Gravar("a.txt", Codificacoes.Windows1252.GetBytes("ação\n"));
        _repo.Rodar("add", "--", "a.txt");
        _repo.Rodar("commit", "-m", "base");
        Gravar("a.txt", Codificacoes.Windows1252.GetBytes("ação nova\n"));

        var m = await Diff("a.txt");

        m.Esq[0].Should().Be("ação");
        m.Direita!.NomeCodificacao.Should().Be("Windows-1252");
    }
    [Fact]
    public async Task Descartar_restaura_indice_e_arquivo_sem_mudar_os_demais()
    {
        _repo.Commitar("arquivo[1].txt", "original\n", "base");
        _repo.Commitar("arquivo1.txt", "original\n", "vizinho");
        Gravar("arquivo[1].txt", "staging\n");
        _repo.Rodar("add", "--", "arquivo[1].txt");
        Gravar("arquivo[1].txt", "local\n");
        Gravar("arquivo1.txt", "outra alteração\n");

        var resultado = await _servico.DescartarAsync(_repo.Caminho, await Status("arquivo[1].txt"));

        resultado.EhOk.Should().BeTrue(resultado.ToString());
        File.ReadAllText(Path.Combine(_repo.Caminho, "arquivo[1].txt")).Should().Be("original\n");
        _repo.Rodar("diff", "--cached", "--name-only").Should().BeEmpty();
        _repo.Rodar("diff", "--name-only").Should().Be("arquivo1.txt");
    }

    [Fact]
    public async Task Descartar_arquivo_renomeado_restaura_o_nome_original()
    {
        _repo.Commitar("antigo.txt", "original\n", "base");
        _repo.Rodar("mv", "antigo.txt", "novo.txt");

        var resultado = await _servico.DescartarAsync(_repo.Caminho, await Status("novo.txt"));

        resultado.EhOk.Should().BeTrue(resultado.ToString());
        _repo.Rodar("status", "--porcelain").Should().BeEmpty();
        File.Exists(Path.Combine(_repo.Caminho, "antigo.txt")).Should().BeTrue();
        File.Exists(Path.Combine(_repo.Caminho, "novo.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task Descarte_em_lote_restaura_validos_e_aponta_cada_recusa_na_ordem()
    {
        _repo.Commitar("a.txt", "a\n", "a");
        _repo.Commitar("b.txt", "b\n", "b");
        _repo.Commitar("c.txt", "c\n", "c");
        Gravar("a.txt", "editado\n");
        Gravar("b.txt", "editado\n");
        Gravar("c.txt", "prévia\n");
        Gravar("novo.txt", "rascunho\n");
        var arquivos = (await _servico.ListarAsync(_repo.Caminho)).Valor;
        Gravar("c.txt", "edição posterior\n");

        var resultados = await _servico.DescartarAsync(_repo.Caminho,
            [.. new[] { "a.txt", "novo.txt", "c.txt", "b.txt" }.Select(n => arquivos.Single(a => a.Caminho == n))]);

        resultados.Select(r => r.EhOk).Should().Equal(true, false, false, true);
        _repo.Rodar("status", "--porcelain").Should().Be(" M c.txt\n?? novo.txt");
    }

    [Fact]
    public async Task Arquivos_novos_em_lote_sao_conferidos_com_um_status()
    {
        Gravar("um.txt", "1");
        Gravar("dois.txt", "2");
        var novos = (await _servico.ListarAsync(_repo.Caminho)).Valor.Where(a => a.Tipo == TipoAlteracao.Novo).ToArray();
        File.Delete(Path.Combine(_repo.Caminho, "dois.txt"));

        var caminhos = await _servico.LocalizarArquivosNovosAsync(_repo.Caminho, novos);

        caminhos.Should().HaveCount(2);
        caminhos.Single(c => c.EhOk).Valor.Should().EndWith("um.txt");
    }

    [Fact]
    public async Task Descartar_preserva_arquivo_nao_rastreado()
    {
        Gravar("local.txt", "rascunho\n");

        var resultado = await _servico.DescartarAsync(_repo.Caminho, await Status("local.txt"));

        resultado.EhOk.Should().BeFalse();
        File.ReadAllText(Path.Combine(_repo.Caminho, "local.txt")).Should().Be("rascunho\n");
    }

    [Fact]
    public async Task Intervalo_de_dois_commits_consecutivos_inclui_as_mudancas_do_mais_antigo()
    {
        // O caso do Victor: o mais antigo mexe num arquivo e o filho dele, em outros dois. A..B mostraria só os do filho.
        _repo.Commitar("PedidoService.java", "pedido\n", "mais antigo");
        var antigo = _repo.Rodar("rev-parse", "HEAD");
        _repo.Commitar("ProdutoUnidadeService.java", "produto\n", "filho, parte 1");
        _repo.Commitar("ProdutoUnidadeServiceTest.java", "teste\n", "filho, parte 2");
        _repo.Rodar("reset", "--soft", "HEAD~2");
        _repo.Rodar("commit", "-m", "filho direto do mais antigo");
        var novo = _repo.Rodar("rev-parse", "HEAD");

        var intervalo = new RevisoesDoDiff(novo, antigo, IncluirAntes: true);
        var arquivos = await _servico.ListarRevisoesAsync(_repo.Caminho, intervalo);
        arquivos.Valor.Select(a => a.Caminho).Should().BeEquivalentTo("PedidoService.java", "ProdutoUnidadeService.java", "ProdutoUnidadeServiceTest.java");
        var pedido = arquivos.Valor.Single(a => a.Caminho == "PedidoService.java");
        pedido.Tipo.Should().Be(TipoAlteracao.Adicionado);
        (await _servico.MontarRevisoesAsync(_repo.Caminho, pedido, intervalo)).Valor.Direita!.Linhas.Should().Equal("pedido");

        (await _servico.ListarRevisoesAsync(_repo.Caminho, new RevisoesDoDiff(novo, antigo))).Valor
            .Should().HaveCount(2, "sem IncluirAntes continua sendo A..B");
    }

    [Fact]
    public async Task Intervalo_a_partir_do_commit_raiz_compara_com_a_arvore_vazia()
    {
        var raiz = _repo.Rodar("rev-list", "--max-parents=0", "HEAD");
        _repo.Commitar("a.txt", "a\n", "segundo");
        var novo = _repo.Rodar("rev-parse", "HEAD");

        var intervalo = new RevisoesDoDiff(novo, raiz, IncluirAntes: true);
        var arquivos = await _servico.ListarRevisoesAsync(_repo.Caminho, intervalo);
        arquivos.EhOk.Should().BeTrue(arquivos.ToString());
        arquivos.Valor.Select(a => a.Caminho).Should().BeEquivalentTo("README.md", "a.txt");
        arquivos.Valor.Should().OnlyContain(a => a.Tipo == TipoAlteracao.Adicionado);
        (await _servico.MontarRevisoesAsync(_repo.Caminho, arquivos.Valor[0], intervalo)).EhOk.Should().BeTrue();
    }

    [Fact]
    public async Task Estados_comparam_branches_divergentes_e_o_intervalo_e_recusado()
    {
        _repo.Rodar("branch", "outra");
        _repo.Commitar("so-na-main.txt", "main\n", "na main");
        var antes = _repo.Rodar("rev-parse", "HEAD");
        _repo.Rodar("checkout", "outra");
        _repo.Commitar("so-na-outra.txt", "outra\n", "na outra");
        var depois = _repo.Rodar("rev-parse", "HEAD");
        var revisoes = new RevisoesDoDiff(depois, antes);

        var estados = await _servico.ListarRevisoesAsync(_repo.Caminho, revisoes);
        estados.Valor.Should().Contain(a => a.Caminho == "so-na-main.txt" && a.Tipo == TipoAlteracao.Excluido);
        estados.Valor.Should().Contain(a => a.Caminho == "so-na-outra.txt" && a.Tipo == TipoAlteracao.Adicionado);
        var intervalo = await _servico.ListarRevisoesAsync(_repo.Caminho, revisoes with { IncluirAntes = true });
        intervalo.EhOk.Should().BeFalse();
        intervalo.Erro.Causa.Should().Contain("ancestral");
    }

    [Fact]
    public async Task Limite_do_clone_raso_nao_conta_como_commit_raiz()
    {
        _repo.Commitar("antes.txt", "antes\n", "primeiro do intervalo");
        var antes = _repo.Rodar("rev-parse", "HEAD");
        _repo.Commitar("depois.txt", "depois\n", "segundo do intervalo");
        var depois = _repo.Rodar("rev-parse", "HEAD");
        var clone = Path.Combine(_repo.Raiz, "raso");
        _repo.Rodar("clone", "--depth=2", new Uri(_repo.Caminho).AbsoluteUri, clone);
        var revisoes = new RevisoesDoDiff(depois, antes);

        var intervalo = await _servico.PrepararIntervaloAsync(clone, revisoes);
        intervalo.EhOk.Should().BeFalse();
        intervalo.Erro.Causa.Should().Contain("pai do primeiro commit");
        var estados = await _servico.ListarRevisoesAsync(clone, revisoes);
        estados.Valor.Should().ContainSingle().Which.Caminho.Should().Be("depois.txt");
    }

    [Fact]
    public async Task Intervalo_a_partir_de_um_merge_usa_o_primeiro_pai()
    {
        _repo.Rodar("checkout", "-b", "lado");
        _repo.Commitar("lado.txt", "lado\n", "no lado");
        _repo.Rodar("checkout", "main");
        _repo.Commitar("main.txt", "main\n", "na main");
        _repo.Rodar("merge", "--no-ff", "-m", "merge do lado", "lado");
        var merge = _repo.Rodar("rev-parse", "HEAD");
        _repo.Commitar("depois.txt", "depois\n", "depois do merge");
        var novo = _repo.Rodar("rev-parse", "HEAD");

        var arquivos = await _servico.ListarRevisoesAsync(_repo.Caminho, new RevisoesDoDiff(novo, merge, IncluirAntes: true));
        arquivos.Valor.Select(a => a.Caminho).Should().BeEquivalentTo(["lado.txt", "depois.txt"], "o primeiro pai do merge é o commit da main");
    }

    [Fact]
    public async Task Diff_do_commit_e_entre_revisoes_ignora_alteracao_local()
    {
        _repo.Commitar("historico.txt", "primeira\n", "primeira versão");
        var antes = _repo.Rodar("rev-parse", "HEAD");
        _repo.Commitar("historico.txt", "segunda\n", "segunda versão");
        var depois = _repo.Rodar("rev-parse", "HEAD");
        Gravar("historico.txt", "rascunho local\n");

        foreach (var revisoes in new[] { new RevisoesDoDiff(depois), new RevisoesDoDiff(depois, antes) })
        {
            var arquivos = await _servico.ListarRevisoesAsync(_repo.Caminho, revisoes);
            arquivos.EhOk.Should().BeTrue(arquivos.ToString());
            var arquivo = arquivos.Valor.Should().ContainSingle().Subject;
            var diff = await _servico.MontarRevisoesAsync(_repo.Caminho, arquivo, revisoes);
            diff.EhOk.Should().BeTrue(diff.ToString());
            diff.Valor.Novo.Should().BeFalse();
            diff.Valor.Esquerda!.Linhas.Should().ContainSingle().Which.Should().Be("primeira");
            diff.Valor.Direita!.Linhas.Should().ContainSingle().Which.Should().Be("segunda");
        }

        File.ReadAllText(Path.Combine(_repo.Caminho, "historico.txt")).Should().Be("rascunho local\n");
    }

    [Fact]
    public async Task Previa_de_imagem_mostra_as_revisoes_e_aceita_um_lado_ausente()
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jZocAAAAASUVORK5CYII=");
        Gravar("amostra.png", png);

        var nova = await Diff("amostra.png");
        nova.Motivo.Should().Be(SemTexto.Imagem);
        nova.ImagemEsquerda.Should().BeNull();
        nova.ImagemDireita.Should().Equal(png);

        _repo.Rodar("add", "amostra.png");
        _repo.Rodar("commit", "-m", "adiciona imagem");
        var comImagem = _repo.Rodar("rev-parse", "HEAD");
        File.Delete(Path.Combine(_repo.Caminho, "amostra.png"));

        var excluida = await Diff("amostra.png");
        excluida.ImagemEsquerda.Should().Equal(png);
        excluida.ImagemDireita.Should().BeNull();

        var revisoes = new RevisoesDoDiff(comImagem);
        var arquivos = await _servico.ListarRevisoesAsync(_repo.Caminho, revisoes);
        var historico = await _servico.MontarRevisoesAsync(_repo.Caminho, arquivos.Valor.Single(), revisoes);
        historico.Valor.ImagemDireita.Should().Equal(png);
    }

    [Fact]
    public async Task Exclusao_localiza_apenas_o_arquivo_novo_e_recusa_se_for_adicionado()
    {
        const string arquivo = "imagem nova.png";
        Gravar(arquivo, "conteúdo\n");
        Gravar("outro.txt", "outro\n");
        var novo = await Status(arquivo);

        var local = (await _servico.LocalizarArquivosNovosAsync(_repo.Caminho, [novo])).Single();

        local.EhOk.Should().BeTrue();
        local.Valor.Should().Be(Path.Combine(_repo.Caminho, arquivo));
        _repo.Rodar("add", "--", arquivo);

        (await _servico.LocalizarArquivosNovosAsync(_repo.Caminho, [novo])).Single().EhOk.Should().BeFalse();
        File.Exists(Path.Combine(_repo.Caminho, arquivo)).Should().BeTrue();
        File.Exists(Path.Combine(_repo.Caminho, "outro.txt")).Should().BeTrue();
    }


    [Fact]
    public async Task Escopos_locais_comparam_head_indice_e_area_de_trabalho()
    {
        const string caminho = "escopos.txt";
        _repo.Commitar(caminho, "commit\n", "base");
        Gravar(caminho, "staging\n");
        _repo.Rodar("add", "--", caminho);
        Gravar(caminho, "local\n");
        Gravar("novo.txt", "novo\n");

        var naStaging = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.Staging)).Valor;
        var naPasta = (await _servico.ListarLocaisAsync(_repo.Caminho, EscopoDoDiff.AreaDeTrabalho)).Valor;
        var diffStaging = (await _servico.MontarLocalAsync(_repo.Caminho, naStaging.Single(), EscopoDoDiff.Staging)).Valor;
        var diffPasta = (await _servico.MontarLocalAsync(_repo.Caminho, naPasta.Single(a => a.Caminho == caminho), EscopoDoDiff.AreaDeTrabalho)).Valor;

        naPasta.Select(a => a.Caminho).Should().BeEquivalentTo([caminho, "novo.txt"]);
        diffStaging.Esq.Should().Equal("commit");
        diffStaging.Dir.Should().Equal("staging");
        diffPasta.Esq.Should().Equal("staging");
        diffPasta.Dir.Should().Equal("local");
    }

    [Fact]
    public async Task Area_de_trabalho_mostra_exclusao_de_arquivo_ja_preparado()
    {
        const string caminho = "preparado.txt";
        Gravar(caminho, "conteúdo\n");
        _repo.Rodar("add", "--", caminho);
        File.Delete(Path.Combine(_repo.Caminho, caminho));
        var arquivo = await Status(caminho);

        var diffStaging = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.Staging)).Valor;
        var diffPasta = (await _servico.MontarLocalAsync(_repo.Caminho, arquivo, EscopoDoDiff.AreaDeTrabalho)).Valor;

        diffStaging.Novo.Should().BeTrue();
        diffPasta.Excluido.Should().BeTrue();
        diffPasta.Esq.Should().Equal("conteúdo");
    }

}
