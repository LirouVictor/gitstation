using System.Text;

namespace GitStation.Tests.Diff;

public sealed class ConflitoTests : IDisposable
{
    readonly RepositorioDescartavel _repo = RepositorioDescartavel.Criar();
    readonly ServicoConflito _servico = new(GitDeTeste.Criar());

    public void Dispose() => _repo.Dispose();

    void Gravar(string arquivo, byte[] bytes) => File.WriteAllBytes(Path.Combine(_repo.Caminho, arquivo), bytes);

    /// <summary>Deixa p.txt divergente: a branch "outra" e a main mudam a mesma linha.</summary>
    void Divergir(string arquivo = "p.txt", string fim = "\n")
    {
        Gravar(arquivo, Encoding.UTF8.GetBytes($"a{fim}b{fim}c{fim}"));
        _repo.Rodar("add", "--", arquivo);
        _repo.Rodar("commit", "-m", "base");
        _repo.Rodar("checkout", "-b", "outra");
        Gravar(arquivo, Encoding.UTF8.GetBytes($"a{fim}B OUTRA{fim}c{fim}"));
        _repo.Rodar("commit", "-am", "outra");
        _repo.Rodar("checkout", "main");
        Gravar(arquivo, Encoding.UTF8.GetBytes($"a{fim}B MAIN{fim}c{fim}"));
        _repo.Rodar("commit", "-am", "main");
    }

    void RodarEsperandoFalha(params string[] args)
    {
        var acao = () => _repo.Rodar(args);
        acao.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Cherry_pick_nomeia_commit_e_branch()
    {
        Divergir();
        RodarEsperandoFalha("cherry-pick", "outra");

        var lados = await _servico.LerLadosAsync(_repo.Caminho);
        var lista = (await _servico.ListarAsync(_repo.Caminho)).Valor;

        lados.Operacao.Should().Be("cherry-pick");
        lados.DetalheEntrando.Should().Contain("outra");
        lados.TituloAtual.Should().Be("main");
        (lados.RevisaoAtual, lados.RevisaoEntrando).Should().Be(("HEAD", "CHERRY_PICK_HEAD"));
        var naLista = lista.Should().ContainSingle().Which;
        naLista.CodigoStatus.Should().Be("UU");
        naLista.Linhas.Should().NotBeNull();
        naLista.Linhas!.Adicionadas.Should().BeGreaterThan(0);
        var arquivo = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;
        arquivo.Atual.Should().Equal("a", "B MAIN", "c");
        arquivo.Entrando.Should().Equal("a", "B OUTRA", "c");
        arquivo.Juncao.Conflitos.Should().ContainSingle();
    }

    [Fact]
    public async Task Merge_nomeia_os_lados_pelas_branches()
    {
        Divergir();
        RodarEsperandoFalha("merge", "outra");

        var lados = await _servico.LerLadosAsync(_repo.Caminho);

        lados.Operacao.Should().Be("merge");
        lados.TituloEntrando.Should().Be("outra");
        lados.UsarEntrando.Should().Be("Usar da outra");
        lados.TituloAtual.Should().Be("main");
        lados.UsarAtual.Should().Be("Manter a main");
        lados.ConsultaEntrando("UU").Should().Be(new ConsultaDoLado("MERGE_HEAD", null));
    }

    [Fact]
    public async Task Rebase_inverte_os_lados()
    {
        Divergir();
        _repo.Rodar("checkout", "outra");
        RodarEsperandoFalha("rebase", "main");

        var lados = await _servico.LerLadosAsync(_repo.Caminho);

        lados.Operacao.Should().Be("rebase");
        lados.TituloAtual.Should().Be("Nova base");
        (lados.RevisaoAtual, lados.RevisaoEntrando).Should().Be(("HEAD", "REBASE_HEAD"));
        lados.DetalheEntrando.Should().Contain("outra");
    }

    [Fact]
    public async Task Revert_nomeia_a_reversao()
    {
        _repo.Commitar("p.txt", "a\nb\nc\n", "base");
        _repo.Commitar("p.txt", "a\nB1\nc\n", "muda");
        _repo.Commitar("p.txt", "a\nB2\nc\n", "muda de novo");
        RodarEsperandoFalha("revert", "--no-edit", "HEAD~1");

        var lados = await _servico.LerLadosAsync(_repo.Caminho);

        lados.Operacao.Should().Be("revert");
        lados.TituloEntrando.Should().Be("Reversão");
        lados.ConsultaEntrando("UU").Disponivel.Should().BeFalse("a reversão não é um commit com o conteúdo que vem");
    }

    [Fact]
    public async Task Stash_nomeia_a_alteracao_entrando()
    {
        _repo.Commitar("p.txt", "a\nb\nc\n", "base");
        Gravar("p.txt", Encoding.UTF8.GetBytes("a\nSTASH\nc\n"));
        _repo.Rodar("stash", "push");
        _repo.Commitar("p.txt", "a\nMAIN\nc\n", "main");
        RodarEsperandoFalha("stash", "pop");

        (await _servico.LerLadosAsync(_repo.Caminho)).Operacao.Should().Be("stash");
    }

    [Fact]
    public async Task Carrega_a_juncao_com_uma_linha_de_aviso_por_conflito()
    {
        Divergir();
        _repo.Rodar("config", "merge.conflictStyle", "diff3");
        RodarEsperandoFalha("merge", "outra");

        var c = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;

        c.Atual.Should().Equal("a", "B MAIN", "c");
        c.Entrando.Should().Equal("a", "B OUTRA", "c");
        c.Juncao.Conflitos.Should().ContainSingle();
        c.Juncao.Conflitos[0].Base.Should().Equal("b");
        c.Juncao.Resultado.Should().HaveCount(3);
        JuncaoConflito.Pendentes(c.Juncao.Resultado).Should().ContainKey(1).WhoseValue.Should().Be(1);
    }

    [Fact]
    public void Texto_com_marcador_comum_do_git_nao_e_confundido_com_conflito()
    {
        const int tamanho = 12;
        var abre = new string('<', tamanho) + " atual";
        var fecha = new string('>', tamanho) + " entrando";

        var j = JuncaoConflito.Ler(["<<<<<<< HEAD", abre, "x", new string('=', tamanho), "y", fecha, "fim"], tamanho);

        j.Conflitos.Should().ContainSingle();
        j.Resultado[0].Should().Be("<<<<<<< HEAD");
        j.Conflitos[0].Linhas(EscolhaConflito.AtualDepoisEntrando).Should().Equal("x", "y");
        j.Conflitos[0].Linhas(EscolhaConflito.EntrandoDepoisAtual).Should().Equal("y", "x");
    }

    [Fact]
    public async Task Nao_salva_com_conflito_pendente()
    {
        Divergir();
        RodarEsperandoFalha("merge", "outra");
        var c = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;

        var r = await _servico.GravarAsync(_repo.Caminho, c, c.Juncao.Resultado);

        r.EhOk.Should().BeFalse();
        r.Erro.Causa.Should().Contain("1 conflito");
    }

    [Fact]
    public async Task Salva_com_o_fim_de_linha_da_pasta_de_trabalho_e_marca_resolvido()
    {
        Divergir(fim: "\r\n");
        RodarEsperandoFalha("merge", "outra");
        var c = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;

        var r = await _servico.GravarAsync(_repo.Caminho, c, ["a", "ESCOLHIDO", "c"]);

        r.EhOk.Should().BeTrue();
        File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt")).Should().Equal(Encoding.UTF8.GetBytes("a\r\nESCOLHIDO\r\nc\r\n"));
        (await _servico.ListarAsync(_repo.Caminho)).Valor.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Preserva_o_arquivo_quando_o_disco_ou_indice_mudou_depois_da_previa(bool marcarResolvido)
    {
        Divergir();
        RodarEsperandoFalha("merge", "outra");
        var antes = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;
        if (marcarResolvido) _repo.Rodar("add", "--", "p.txt");
        else Gravar("p.txt", "resolução de outro editor\n"u8.ToArray());
        var conteudo = File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt"));
        var status = _repo.Rodar("status", "--porcelain");

        var resultado = await _servico.GravarAsync(_repo.Caminho, antes, ["escolha antiga"]);

        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Contain("mudou");
        _repo.Rodar("status", "--porcelain").Should().Be(status);
        File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt")).Should().Equal(conteudo);
    }

    [Fact]
    public async Task Recusa_previa_quando_o_contexto_do_repositorio_mudou()
    {
        Divergir();
        _repo.Rodar("branch", "paralela");
        RodarEsperandoFalha("merge", "outra");
        var antes = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;
        _repo.Rodar("symbolic-ref", "HEAD", "refs/heads/paralela");
        var conteudo = File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt"));

        var resultado = await _servico.GravarAsync(_repo.Caminho, antes, ["escolha em outra branch"]);

        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Contain("mudou");
        _repo.Rodar("ls-files", "-u").Should().NotBeEmpty();
        File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt")).Should().Equal(conteudo);
    }

    [Fact]
    public async Task Escolha_por_arquivo_nao_exclui_depois_de_edicao_externa()
    {
        Divergir();
        RodarEsperandoFalha("merge", "outra");
        var arquivo = (await _servico.ListarAsync(_repo.Caminho)).Valor.Single();
        var previa = (await _servico.PrepararEscolhaAsync(_repo.Caminho, arquivo)).Valor;
        Gravar("p.txt", "edição externa"u8.ToArray());

        var resultado = await _servico.ResolverAsync(_repo.Caminho, previa, LadoEscolhido.Excluir);

        resultado.EhOk.Should().BeFalse();
        File.ReadAllBytes(Path.Combine(_repo.Caminho, "p.txt")).Should().Equal("edição externa"u8.ToArray());
        _repo.Rodar("ls-files", "-u").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Falha_no_git_add_restaura_conteudo_e_mantem_conflito()
    {
        Divergir();
        RodarEsperandoFalha("merge", "outra");
        var arquivo = Path.Combine(_repo.Caminho, "p.txt");
        var original = File.ReadAllBytes(arquivo);
        var previa = (await _servico.CarregarAsync(_repo.Caminho, "p.txt")).Valor;
        File.WriteAllText(Path.Combine(_repo.Caminho, ".git", "index.lock"), "");

        var resultado = await _servico.GravarAsync(_repo.Caminho, previa, ["escolha"]);

        resultado.EhOk.Should().BeFalse();
        resultado.Erro.Causa.Should().Contain("git add");
        File.ReadAllBytes(arquivo).Should().Equal(original);
        _repo.Rodar("ls-files", "-u").Should().NotBeEmpty();
    }

    [Fact]
    public async Task Binario_em_conflito_fica_com_o_lado_escolhido()
    {
        Gravar("b.bin", [1, 0, 1]);
        _repo.Rodar("add", "--", "b.bin");
        _repo.Rodar("commit", "-m", "base");
        _repo.Rodar("checkout", "-b", "outra");
        Gravar("b.bin", [2, 0, 2]);
        _repo.Rodar("commit", "-am", "outra");
        _repo.Rodar("checkout", "main");
        Gravar("b.bin", [3, 0, 3]);
        _repo.Rodar("commit", "-am", "main");
        RodarEsperandoFalha("merge", "outra");
        var arquivo = (await _servico.ListarAsync(_repo.Caminho)).Valor.Single();

        var abertura = (await _servico.AbrirAsync(_repo.Caminho, arquivo)).Valor;
        abertura.Should().BeOfType<AberturaDoConflito.Escolha>().Which.Previa.Forma.Should().Be(FormaDeResolver.EscolherLado);
        (await _servico.ResolverAsync(_repo.Caminho, arquivo, LadoEscolhido.Entrando)).EhOk.Should().BeTrue();

        File.ReadAllBytes(Path.Combine(_repo.Caminho, "b.bin")).Should().Equal(2, 0, 2);
        (await _servico.ListarAsync(_repo.Caminho)).Valor.Should().BeEmpty();
    }

    [Theory]
    [InlineData(LadoEscolhido.Excluir, false)]
    [InlineData(LadoEscolhido.Manter, true)]
    public async Task Excluido_de_um_lado_pergunta_se_fica(LadoEscolhido lado, bool existeDepois)
    {
        _repo.Commitar("p.txt", "a\n", "base");
        _repo.Rodar("checkout", "-b", "outra");
        _repo.Rodar("rm", "p.txt");
        _repo.Rodar("commit", "-m", "remove");
        _repo.Rodar("checkout", "main");
        _repo.Commitar("p.txt", "a mudou\n", "muda");
        RodarEsperandoFalha("merge", "outra");
        var arquivo = (await _servico.ListarAsync(_repo.Caminho)).Valor.Single();

        var abertura = (await _servico.AbrirAsync(_repo.Caminho, arquivo)).Valor;
        abertura.Should().BeOfType<AberturaDoConflito.Escolha>().Which.Previa.Forma.Should().Be(FormaDeResolver.ManterOuExcluir);
        (await _servico.ResolverAsync(_repo.Caminho, arquivo, lado)).EhOk.Should().BeTrue();

        File.Exists(Path.Combine(_repo.Caminho, "p.txt")).Should().Be(existeDepois);
        (await _servico.ListarAsync(_repo.Caminho)).Valor.Should().BeEmpty();
    }

    [Fact]
    public void Analise_acha_o_bloco_de_cada_lado_e_as_ancoras_chegam_ao_fim()
    {
        string[] atual = ["a", "b1", "b2", "c", "d"];
        string[] entrando = ["a", "x", "c", "d", "e"];
        var marca = JuncaoConflito.TextoDaMarca(1, 1);
        string[] resultado = ["a", marca, "c", "d", "e"];

        var analise = AnaliseConflito.Analisar(atual, entrando, resultado);

        var p = analise.Pendentes.Single();
        p.LinhaResultado.Should().Be(1);
        (p.AtualIni, p.AtualLen).Should().Be((1, 2));
        (p.EntrandoIni, p.EntrandoLen).Should().Be((1, 1));
        analise.LinhasQueVieram.Should().Equal(4);
        analise.Ancoras[^1].Should().Equal(5, 5, 5);
        analise.Ancoras.Zip(analise.Ancoras.Skip(1)).Should().OnlyContain(q => q.First.Zip(q.Second).All(v => v.First <= v.Second));
    }

    [Fact]
    public void Marca_sai_no_idioma_da_interface_e_a_de_qualquer_idioma_continua_pendente()
    {
        var anterior = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en");
            var ingles = JuncaoConflito.TextoDaMarca(2, 3);
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
            var portugues = JuncaoConflito.TextoDaMarca(1, 3);

            ingles.Should().Be("    ⚠  Conflict 2 of 3   —   pick a side or edit here");
            portugues.Should().Be("    ⚠  Conflito 1 de 3   —   escolha um lado ou edite aqui", "arquivo marcado antes da tradução tem este texto");
            JuncaoConflito.Pendentes(["a", portugues, "b", ingles, "Conflict 9 of 9 sem o aviso"]).Should().Equal(new Dictionary<int, int> { [1] = 1, [2] = 3 });
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = anterior;
        }
    }

    [Fact]
    public void Expressao_do_conflito_js_le_a_marca_nos_dois_idiomas()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        var fonte = File.ReadAllText(Path.Combine(pasta!.FullName, "src", "GitStation.App", "Monaco", "conflito.js"));
        var corpo = System.Text.RegularExpressions.Regex.Match(fonte, @"const MARCA = /(?<re>.+)/;").Groups["re"].Value;
        var marca = new System.Text.RegularExpressions.Regex(corpo);

        foreach (var (texto, numero) in new[] { ("    ⚠  Conflito 3 de 4   —   escolha um lado ou edite aqui", "3"), ("    ⚠  Conflict 2 of 4   —   pick a side or edit here", "2") })
            marca.Match(texto).Groups[1].Value.Should().Be(numero, texto);
        marca.IsMatch("Conflict 2 of 4").Should().BeFalse("sem o aviso não é marca");
    }

    [Fact]
    public void Analise_separa_o_conflito_de_uma_alteracao_vizinha_ja_juntada()
    {
        string[] atual = ["inicio", "config antiga", "lado atual", "fim"];
        string[] entrando = ["inicio", "config nova", "lado entrante", "fim"];
        string[] resultado = ["inicio", "config nova", JuncaoConflito.TextoDaMarca(1, 1), "fim"];
        ConflitoTexto[] conflitos = [new(1, ["lado atual"], ["base"], ["lado entrante"])];

        var posicao = AnaliseConflito.Analisar(atual, entrando, resultado, conflitos).Pendentes.Single();

        (posicao.AtualIni, posicao.AtualLen).Should().Be((2, 1));
        (posicao.EntrandoIni, posicao.EntrandoLen).Should().Be((2, 1));
    }
}
