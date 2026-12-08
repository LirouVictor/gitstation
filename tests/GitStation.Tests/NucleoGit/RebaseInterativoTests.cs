using GitStation.Core.Historico;
using GitStation.Core.Localizacao;
using GitStation.Core.Operacoes.RebaseInterativo;

namespace GitStation.Tests.NucleoGit;

public sealed class RebaseInterativoTests : NucleoGitBase
{
    GitAvancado Avancado => new(GitExec, Consultas, new ExploradorGit(GitExec));
    ExecucaoDoRebase Execucao => new(GitExec, Consultas, Avancado);
    PreparoDoRebase Preparo => new(GitExec, Avancado);

    string Head(string revisao = "HEAD") => Repo.Rodar("rev-parse", revisao);

    async Task<PreviaDoRebase> PrepararAsync(string baseDoRebase)
    {
        var previa = await Preparo.PrepararAsync(Repo.Caminho, baseDoRebase);
        previa.EhOk.Should().BeTrue(previa.ToString());
        return previa.Valor;
    }

    static Dictionary<string, string> Sem() => new(StringComparer.Ordinal);

    [Fact]
    public async Task Executa_reword_squash_fixup_drop_e_ordem_com_as_mensagens_escritas_e_backup()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        Repo.Commitar("a.txt", "a2\n", "fixup! Primeiro");
        Repo.Commitar("c.txt", "c\n", "Terceiro\n\nCorpo do terceiro");
        Repo.Commitar("d.txt", "d\n", "Descartável");
        var original = Head();
        var previa = await PrepararAsync(inicio);
        previa.Commits.Select(c => c.Autor).Should().OnlyContain(a => a.Length > 0);
        previa.Mensagens[previa.Commits[3].Hash].Should().Be("Terceiro\n\nCorpo do terceiro");

        var h = previa.Commits.Select(c => c.Hash).ToArray();
        var passos = PlanoDeRebase.Autosquash(previa.PassosIniciais, hash => previa.Commits.First(c => c.Hash == hash).Assunto).ToList();
        passos.Select(p => (p.Acao, p.Hash)).Should().Equal(
            (AcaoDoPasso.Pick, h[0]), (AcaoDoPasso.Fixup, h[2]), (AcaoDoPasso.Pick, h[1]), (AcaoDoPasso.Pick, h[3]), (AcaoDoPasso.Pick, h[4]));
        passos[2] = passos[2] with { Acao = AcaoDoPasso.Reword };
        passos[3] = passos[3] with { Acao = AcaoDoPasso.Squash };
        passos[4] = passos[4] with { Acao = AcaoDoPasso.Drop };
        var editadas = new Dictionary<string, string>(StringComparer.Ordinal) { [h[1]] = "Segundo, com o terceiro junto" };

        var estado = await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, editadas, new()));

        estado.EhOk.Should().BeTrue(estado.ToString());
        estado.Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido, estado.Valor.Detalhe);
        Repo.Rodar("log", "--format=%s", $"{inicio}..HEAD").Split('\n').Should().Equal("Segundo, com o terceiro junto", "Primeiro");
        Repo.Rodar("show", "HEAD~1:a.txt").Should().Be("a2");
        File.Exists(Arquivo("d.txt")).Should().BeFalse();
        File.Exists(Arquivo("c.txt")).Should().BeTrue();
        Repo.Rodar("rev-parse", estado.Valor.Backup).Should().Be(original);
        estado.Valor.Detalhe.Should().Contain(estado.Valor.Backup);
        (await Execucao.EstadoAsync(Repo.Caminho)).Should().BeNull();
    }

    [Fact]
    public async Task Para_em_editar_e_salva_as_alteracoes_no_proprio_commit()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var previa = await PrepararAsync(inicio);
        var passos = new[] { new PassoDoPlano(AcaoDoPasso.Edit, previa.Commits[0].Hash), new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[1].Hash) };

        var parado = await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new(Backup: false)));

        parado.Valor.Situacao.Should().Be(SituacaoDoRebase.Editar, parado.Valor.Detalhe);
        parado.Valor.Passo!.Hash.Should().Be(previa.Commits[0].Hash);
        (parado.Valor.Feitos, parado.Valor.Total).Should().Be((1, 2));
        Escrever("a.txt", "a editado\n");
        var fim = await Execucao.SalvarEdicaoAsync(Repo.Caminho);
        fim.Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido, fim.Valor.Detalhe);
        Repo.Rodar("show", "HEAD~1:a.txt").Should().Be("a editado");
        Repo.Rodar("log", "-1", "--format=%s", "HEAD~1").Should().Be("Primeiro");
        Repo.Rodar("for-each-ref", "refs/heads/backup/").Should().BeEmpty();
    }

    [Fact]
    public async Task Editar_preparado_mostra_o_commit_contra_o_pai_e_refaz_com_a_mesma_mensagem()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro\n\nCorpo");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var previa = await PrepararAsync(inicio);
        var autor = Repo.Rodar("log", "-1", "--format=%an <%ae> %ad", previa.Commits[0].Hash);
        var passos = new[] { new PassoDoPlano(AcaoDoPasso.Edit, previa.Commits[0].Hash), new PassoDoPlano(AcaoDoPasso.Edit, previa.Commits[1].Hash) };
        (await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new(Backup: false)))).Valor.Situacao.Should().Be(SituacaoDoRebase.Editar);

        (await Execucao.PrepararEdicaoAsync(Repo.Caminho)).EhOk.Should().BeTrue();
        (await Execucao.PrepararEdicaoAsync(Repo.Caminho)).EhOk.Should().BeTrue("preparar de novo não tira mais um commit");
        Head().Should().Be(inicio);
        Repo.Rodar("diff", "--cached", "--name-only").Should().Be("a.txt");
        Escrever("a.txt", "a editado\n");
        var segundo = await Execucao.SalvarEdicaoAsync(Repo.Caminho);
        segundo.Valor.Situacao.Should().Be(SituacaoDoRebase.Editar, segundo.Valor.Detalhe);
        segundo.Valor.Passo!.Hash.Should().Be(previa.Commits[1].Hash);
        (await Execucao.PrepararEdicaoAsync(Repo.Caminho)).EhOk.Should().BeTrue();
        (await Execucao.PularAsync(Repo.Caminho)).Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido);

        Repo.Rodar("log", "-1", "--format=%B", "HEAD~1").Should().Be("Primeiro\n\nCorpo");
        Repo.Rodar("log", "-1", "--format=%an <%ae> %ad", "HEAD~1").Should().Be(autor);
        Repo.Rodar("show", "HEAD~1:a.txt").Should().Be("a editado");
        Repo.Rodar("show", "HEAD:b.txt").Should().Be("b");
        Repo.Rodar("log", "--format=%s", $"{inicio}..HEAD").Split('\n').Should().Equal("Segundo", "Primeiro");
    }

    [Fact]
    public async Task Conflito_para_na_janela_e_continua_depois_de_resolvido()
    {
        var inicio = Head();
        Repo.Commitar("x.txt", "1\n", "Um");
        Repo.Commitar("x.txt", "2\n", "Dois");
        var previa = await PrepararAsync(inicio);
        var passos = new[] { new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[1].Hash), new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[0].Hash) };

        var estado = await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new()));

        estado.Valor.Situacao.Should().Be(SituacaoDoRebase.Conflito);
        estado.Valor.Arquivos.Should().Equal("x.txt");
        (await Execucao.ContinuarAsync(Repo.Caminho)).Valor.Situacao.Should().Be(SituacaoDoRebase.Conflito);
        Escrever("x.txt", "resolvido\n");
        Repo.Rodar("add", "x.txt");
        var seguiu = await Execucao.ContinuarAsync(Repo.Caminho);
        seguiu.Valor.Situacao.Should().Be(SituacaoDoRebase.Conflito, "o segundo commit também mexe na mesma linha");
        Escrever("x.txt", "final\n");
        Repo.Rodar("add", "x.txt");
        (await Execucao.ContinuarAsync(Repo.Caminho)).Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido);
        File.ReadAllText(Arquivo("x.txt")).Should().Be("final\n");
    }

    [Fact]
    public async Task Abortar_volta_a_branch_e_apaga_o_backup_local()
    {
        var inicio = Head();
        Repo.Commitar("x.txt", "1\n", "Um");
        Repo.Commitar("x.txt", "2\n", "Dois");
        var original = Head();
        var previa = await PrepararAsync(inicio);
        var passos = new[] { new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[1].Hash), new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[0].Hash) };
        (await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new()))).Valor.Situacao.Should().Be(SituacaoDoRebase.Conflito);

        var abortado = await Execucao.AbortarAsync(Repo.Caminho);

        abortado.Valor.Situacao.Should().Be(SituacaoDoRebase.Abortado);
        Head().Should().Be(original);
        Repo.BranchAtual.Should().Be(previa.Plano.Branch);
        Repo.Rodar("for-each-ref", "refs/heads/backup/").Should().BeEmpty();
        (await Consultas.RebaseEmAndamentoAsync(Repo.Caminho)).Should().BeFalse();
    }

    [Fact]
    public async Task Break_e_exec_que_falha_param_e_seguem_ao_continuar()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var previa = await PrepararAsync(inicio);
        var passos = new[]
        {
            new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[0].Hash), new PassoDoPlano(AcaoDoPasso.Break),
            new PassoDoPlano(AcaoDoPasso.Exec, Comando: "false"), new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[1].Hash),
        };

        var estado = await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new(Backup: false)));
        estado.Valor.Situacao.Should().Be(SituacaoDoRebase.Break);
        var exec = await Execucao.ContinuarAsync(Repo.Caminho);
        exec.Valor.Situacao.Should().Be(SituacaoDoRebase.ComandoFalhou);
        exec.Valor.Passo!.Comando.Should().Be("false");
        (await Execucao.ContinuarAsync(Repo.Caminho)).Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido);
        Repo.Rodar("log", "--format=%s", $"{inicio}..HEAD").Split('\n').Should().Equal("Segundo", "Primeiro");
    }

    [Fact]
    public async Task Rebase_abortado_por_fora_aparece_como_abortado()
    {
        var inicio = Head();
        Repo.Commitar("x.txt", "1\n", "Um");
        Repo.Commitar("x.txt", "2\n", "Dois");
        var previa = await PrepararAsync(inicio);
        var passos = new[] { new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[1].Hash), new PassoDoPlano(AcaoDoPasso.Pick, previa.Commits[0].Hash) };
        (await Execucao.IniciarAsync(Repo.Caminho, new(previa, passos, Sem(), new(Backup: false)))).Valor.Situacao.Should().Be(SituacaoDoRebase.Conflito);

        Repo.Rodar("rebase", "--abort");

        (await Execucao.EstadoAsync(Repo.Caminho))!.Situacao.Should().Be(SituacaoDoRebase.Abortado);
        (await Execucao.EstadoAsync(Repo.Caminho)).Should().BeNull();
    }

    [Fact]
    public async Task Recusa_quando_a_branch_mudou_depois_da_previa()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        var previa = await PrepararAsync(inicio);
        Repo.Commitar("b.txt", "b\n", "Depois da prévia");

        var estado = await Execucao.IniciarAsync(Repo.Caminho, new(previa, previa.PassosIniciais, Sem(), new()));

        estado.EhOk.Should().BeFalse();
        Repo.Rodar("for-each-ref", "refs/heads/backup/").Should().BeEmpty();
    }

    [Fact]
    public async Task Previa_avisa_quando_os_commits_ja_estao_no_origin()
    {
        var inicio = Head();
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        (await PrepararAsync(inicio)).ExigePushForcado.Should().BeFalse();
        Repo.Rodar("update-ref", "refs/remotes/origin/rebase-enviada", Head());
        (await PrepararAsync(inicio)).Remotas.Should().Contain("origin/rebase-enviada");
    }

    [Fact]
    public async Task Texto_aceita_commit_de_outra_branch_pela_branch_e_executa_como_pick()
    {
        var inicio = Head();
        var branch = Repo.Rodar("branch", "--show-current");
        Repo.Rodar("checkout", "-q", "-b", "outra");
        Repo.Commitar("x.txt", "x\n", "Da outra\n\nCorpo da outra");
        var daOutra = Head();
        Repo.Rodar("checkout", "-q", branch);
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        Repo.Commitar("b.txt", "b\n", "Segundo");
        var previa = await PrepararAsync(inicio);
        var editor = new EditorDoPlano(previa);
        ResolvedorDeCommit resolver = (referencia, ct) => Preparo.ResolverCommitAsync(Repo.Caminho, previa.Plano, referencia, ct);

        var sugestoes = await Preparo.CommitsDeForaAsync(Repo.Caminho, previa.Plano);
        sugestoes.Should().ContainSingle(c => c.Hash == daOutra).Which.Origem.Should().Be("outra");

        var linhas = editor.Texto.Split('\n');
        var texto = $"{linhas[0]}\npick outra\n{linhas[1]}\n";
        (await editor.AplicarTextoAsync(texto)).Erro!.Linha.Should().Be(2, "sem resolver, o commit de fora não é aceito");
        var leitura = await editor.AplicarTextoAsync(texto, resolver);
        leitura.EhOk.Should().BeTrue(leitura.Erro?.Mensagem);
        editor.Passos.Select(p => p.Hash).Should().Equal(previa.Commits[0].Hash, daOutra, previa.Commits[1].Hash);
        editor.Erro.Should().BeNull();
        editor.Previa.EhDeFora(daOutra).Should().BeTrue();
        editor.Texto.Should().Contain("Da outra", "volta ao texto com o hash curto e o assunto");
        editor.Resultado.Commits[1].Mensagem.Should().Be("Da outra\n\nCorpo da outra");

        // Sai do texto sem drop (não é da branch) e volta pelo começo do hash.
        (await editor.AplicarTextoAsync(TextoDoPlano.Escrever([editor.Passos[0], editor.Passos[2]], previa.Commits), resolver)).EhOk.Should().BeTrue();
        editor.Passos.Should().HaveCount(2);
        (await editor.AplicarTextoAsync(editor.Texto + $"pick {daOutra[..10]}\n", resolver)).EhOk.Should().BeTrue();

        var estado = await Execucao.IniciarAsync(Repo.Caminho, new(editor.Previa, editor.Passos, editor.MensagensEditadas, new(Backup: false)));
        estado.Valor.Situacao.Should().Be(SituacaoDoRebase.Concluido, estado.Valor.Detalhe);
        Repo.Rodar("log", "--format=%s", $"{inicio}..HEAD").Split('\n').Should().Equal("Da outra", "Segundo", "Primeiro");
        Repo.Rodar("rev-parse", "outra").Should().Be(daOutra, "a outra branch não muda");
    }

    [Fact]
    public async Task Commit_de_fora_recusa_o_que_ja_esta_na_branch_merge_e_referencia_que_nao_existe()
    {
        var inicio = Head();
        var branch = Repo.Rodar("branch", "--show-current");
        Repo.Rodar("checkout", "-q", "-b", "lado");
        Repo.Commitar("l.txt", "l\n", "Do lado");
        Repo.Rodar("checkout", "-q", "-b", "juncao", inicio);
        Repo.Commitar("j.txt", "j\n", "Da junção");
        Repo.Rodar("merge", "-q", "--no-ff", "-m", "Merge do lado", "lado");
        Repo.Rodar("checkout", "-q", branch);
        Repo.Commitar("a.txt", "a\n", "Primeiro");
        var previa = await PrepararAsync(inicio);
        var editor = new EditorDoPlano(previa);
        ResolvedorDeCommit resolver = (referencia, ct) => Preparo.ResolverCommitAsync(Repo.Caminho, previa.Plano, referencia, ct);

        async Task<ErroNoTexto?> Ler(string referencia) => (await editor.AplicarTextoAsync(editor.Texto + $"pick {referencia}\n", resolver)).Erro;

        (await Ler(inicio[..10]))!.Mensagem.Should().Be(Mensagens.Formatar("PlanoCommitJaNaBranch", inicio[..10]));
        (await Ler("juncao"))!.Mensagem.Should().Be(Mensagens.Formatar("PlanoCommitDeMerge", "juncao"));
        var erro = (await Ler("--nao-existe"))!;
        (erro.Linha, erro.Mensagem).Should().Be((2, Mensagens.Formatar("PlanoCommitDesconhecido", "--nao-existe")));
        editor.Passos.Should().ContainSingle("nada entrou no plano");
        editor.InserirDeFora(1, (await Preparo.ResolverCommitAsync(Repo.Caminho, previa.Plano, "lado")).Valor).Should().BeTrue();
        editor.InserirDeFora(0, (await Preparo.ResolverCommitAsync(Repo.Caminho, previa.Plano, "lado")).Valor).Should().BeFalse("já está no plano");
        editor.Remover([1]);
        editor.Passos.Should().ContainSingle();
        editor.Remover([0]);
        editor.Passos.Should().ContainSingle("commit da branch só sai por drop");
    }
}

public sealed class TextoDoPlanoTests
{
    static readonly CommitResumido[] Commits =
    [
        new("aaaa1111aaaa1111", "aaaa111", "", "", "Primeiro"),
        new("bbbb2222bbbb2222", "bbbb222", "", "", "Segundo"),
        new("cccc3333cccc3333", "cccc333", "", "", "Terceiro"),
    ];

    [Fact]
    public void Escreve_e_le_o_mesmo_plano_com_exec_e_break()
    {
        IReadOnlyList<PassoDoPlano> passos =
        [
            new(AcaoDoPasso.Pick, Commits[0].Hash), new(AcaoDoPasso.Exec, Comando: "dotnet test"),
            new(AcaoDoPasso.Fixup, Commits[2].Hash), new(AcaoDoPasso.Break), new(AcaoDoPasso.Reword, Commits[1].Hash),
        ];
        var texto = TextoDoPlano.Escrever(passos, Commits);
        texto.Should().StartWith("pick aaaa111 Primeiro\nexec dotnet test\nfixup cccc333 Terceiro\nbreak\n");
        var lido = TextoDoPlano.Ler(texto, Commits);
        lido.EhOk.Should().BeTrue(lido.Erro?.Mensagem);
        lido.Passos.Should().Equal(passos);
    }

    [Theory]
    [InlineData("pick aaaa111\nsqush bbbb222\npick cccc333", 2, "sqush")]
    [InlineData("pick aaaa111\npick aaaa111\npick cccc333", 2, "aaaa111")]
    [InlineData("pick aaaa111\npick zzzz999\npick cccc333", 2, "zzzz999")]
    [InlineData("pick aaaa111\n# comentário\n\nexec\npick bbbb222\npick cccc333", 4, "exec")]
    [InlineData("pick aaaa111\npick cccc333", 0, "bbbb222")]
    [InlineData("fixup aaaa111\npick bbbb222\npick cccc333", 0, "squash")]
    public void Aponta_a_linha_com_erro(string texto, int linha, string trecho)
    {
        var lido = TextoDoPlano.Ler(texto, Commits);
        lido.EhOk.Should().BeFalse();
        lido.Erro!.Linha.Should().Be(linha);
        lido.Erro.Mensagem.Should().Contain(trecho);
    }

    [Fact]
    public void Aceita_as_letras_do_git()
    {
        var lido = TextoDoPlano.Ler("p aaaa111\ns bbbb222\nd cccc333\nx echo oi\nb", Commits);
        lido.Passos.Select(p => p.Acao).Should().Equal(AcaoDoPasso.Pick, AcaoDoPasso.Squash, AcaoDoPasso.Drop, AcaoDoPasso.Exec, AcaoDoPasso.Break);
    }

    [Fact]
    public void Como_fica_junta_squash_com_mensagem_padrao_e_ignora_fixup()
    {
        var originais = Commits.ToDictionary(c => c.Hash, c => c.Assunto);
        IReadOnlyList<PassoDoPlano> passos =
            [new(AcaoDoPasso.Pick, Commits[0].Hash), new(AcaoDoPasso.Squash, Commits[1].Hash), new(AcaoDoPasso.Fixup, Commits[2].Hash)];
        var resultado = PlanoDeRebase.Montar(passos, originais, new Dictionary<string, string>());
        resultado.Commits.Should().ContainSingle();
        resultado.Commits[0].Mensagem.Should().Be("Primeiro\n\nSegundo");
        resultado.Commits[0].MensagemEditavel.Should().BeTrue();
        resultado.Commits[0].Juntos.Should().HaveCount(2);

        var soFixup = PlanoDeRebase.Montar([new(AcaoDoPasso.Pick, Commits[0].Hash), new(AcaoDoPasso.Fixup, Commits[1].Hash),
            new(AcaoDoPasso.Drop, Commits[2].Hash)], originais, new Dictionary<string, string> { [Commits[0].Hash] = "ignorada" });
        soFixup.Commits[0].Mensagem.Should().Be("Primeiro");
        soFixup.Commits[0].MensagemMudou.Should().BeFalse();
        soFixup.Descartados.Should().Equal(Commits[2].Hash);
    }
}

public sealed class EditorDoPlanoTests
{
    static readonly CommitResumido[] Commits =
    [
        new("aaaa1111aaaa1111", "aaaa111", "", "", "Primeiro"),
        new("bbbb2222bbbb2222", "bbbb222", "", "", "Segundo"),
        new("cccc3333cccc3333", "cccc333", "", "", "fixup! Primeiro"),
        new("dddd4444dddd4444", "dddd444", "", "", "Quarto"),
    ];

    static EditorDoPlano Novo() => new(new PreviaDoRebase(new("base", "head", "feature/x", Commits), Commits,
        Commits.ToDictionary(c => c.Hash, c => c.Assunto, StringComparer.Ordinal), []));

    static string[] Ordem(EditorDoPlano editor) => [.. editor.Passos.Select(p => p.Hash[..1] + ":" + p.Acao)];

    [Fact]
    public void Desligar_autosquash_desfaz_ou_volta_os_marcados_para_manter()
    {
        var editor = Novo();
        editor.TemMarcasDeAutosquash.Should().BeTrue();
        editor.Autosquash();
        Ordem(editor).Should().Equal("a:Pick", "c:Fixup", "b:Pick", "d:Pick");
        editor.DesligarAutosquash();
        Ordem(editor).Should().Equal("a:Pick", "b:Pick", "c:Pick", "d:Pick");

        editor.Autosquash();
        editor.DefinirAcao([3], AcaoDoPasso.Drop);
        editor.DesligarAutosquash();
        Ordem(editor).Should().Equal("a:Pick", "c:Pick", "b:Pick", "d:Drop");
    }

    [Fact]
    public void Acao_em_varios_desfazer_e_refazer()
    {
        var editor = Novo();
        var avisos = 0;
        editor.Mudou += () => avisos++;
        editor.DefinirAcao([1, 3], AcaoDoPasso.Drop);
        Ordem(editor).Should().Equal("a:Pick", "b:Drop", "c:Pick", "d:Drop");
        editor.DefinirAcao([1], AcaoDoPasso.Drop);
        avisos.Should().Be(1, "repetir a mesma ação não muda nada");
        editor.Desfazer();
        Ordem(editor).Should().Equal("a:Pick", "b:Pick", "c:Pick", "d:Pick");
        editor.PodeRefazer.Should().BeTrue();
        editor.Refazer();
        Ordem(editor).Should().Equal("a:Pick", "b:Drop", "c:Pick", "d:Drop");
        editor.PodeRefazer.Should().BeFalse();
    }

    [Fact]
    public void Move_um_bloco_de_selecao_e_arrasta_para_o_fim()
    {
        var editor = Novo();
        editor.Mover([2, 3], -1).Should().Equal(1, 2);
        Ordem(editor).Should().Equal("a:Pick", "c:Pick", "d:Pick", "b:Pick");
        editor.Mover([0], -1).Should().Equal(0);
        editor.MoverPara([0], 4).Should().Equal(3);
        Ordem(editor).Should().Equal("c:Pick", "d:Pick", "b:Pick", "a:Pick");
        editor.Mover([2], 1).Should().Equal(3);
        Ordem(editor).Should().Equal("c:Pick", "d:Pick", "a:Pick", "b:Pick");
    }

    [Fact]
    public async Task Autosquash_texto_exec_e_mensagem_entram_no_historico()
    {
        var editor = Novo();
        editor.Autosquash();
        Ordem(editor).Should().Equal("a:Pick", "c:Fixup", "b:Pick", "d:Pick");
        editor.InserirExec(4, "dotnet test");
        editor.Texto.Should().EndWith("exec dotnet test\n");
        (await editor.AplicarTextoAsync("pick aaaa111\nfixup cccc333\nsquash bbbb222\npick dddd444\nbreak")).EhOk.Should().BeTrue();
        editor.Resultado.Commits[0].Mensagem.Should().Be("Primeiro\n\nSegundo");
        editor.DefinirMensagem(Commits[0].Hash, "Junto");
        editor.Resultado.Commits[0].Mensagem.Should().Be("Junto");
        (await editor.AplicarTextoAsync("pick aaaa111\nsqush bbbb222")).Erro!.Linha.Should().Be(2);
        editor.Passos.Should().HaveCount(5, "texto com erro não troca o plano");
        editor.Remover([4]);
        editor.Passos.Should().HaveCount(4);
        editor.Erro.Should().BeNull();
        editor.Desfazer();
        editor.Desfazer();
        editor.Resultado.Commits[0].Mensagem.Should().Be("Primeiro\n\nSegundo");
    }
}
