using System.Text;
using GitStation.Core.Operacoes.EmAndamento;
using GitStation.Core.Operacoes.Patch;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.Operacoes;

public sealed class AplicarPatchTests : NucleoGitBase
{
    const string Base = "l1\nl2\nl3\nl4\nl5\nl6\nl7\nl8\nl9\nl10\n";

    LeitorDePatch Leitor() => new(GitExec, Consultas);

    AplicarPatch Operacao() => new(Projetos, Dialogos, Progresso, GitExec, Consultas, Leitor(), Resolvedor);

    public AplicarPatchTests() => Repo.Commitar("a.txt", Base, "Base do patch");

    // O patch sai do próprio git (diff da mudança) e a pasta volta ao commit, como se o patch viesse de fora.
    byte[] PatchDe(string arquivo, string conteudo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Arquivo(arquivo))!);
        File.WriteAllText(Arquivo(arquivo), conteudo);
        if (!Repo.Rodar("ls-files", "--", arquivo).Contains(arquivo, StringComparison.Ordinal)) Repo.Rodar("add", "-N", "--", arquivo);
        var patch = Repo.Rodar("diff", "--", arquivo) + "\n";
        Repo.Rodar("reset", "-q", "--", arquivo);
        if (Repo.Rodar("ls-files", "--", arquivo).Length > 0) Repo.Rodar("checkout", "--", arquivo);
        else File.Delete(Arquivo(arquivo));
        return Encoding.UTF8.GetBytes(patch);
    }

    async Task<PreviaDoPatch> PreviaAsync(byte[] patch, DestinoDoPatch destino = DestinoDoPatch.PastaDeTrabalho, bool comoCommit = false)
    {
        var previa = await Leitor().AnalisarAsync(Repo.Caminho, patch, destino, comoCommit);
        previa.EhOk.Should().BeTrue(previa.ToString());
        return previa.Valor;
    }

    async Task<ResultadoDoProjeto<ResultadoDeAplicarPatch>> AplicarAsync(byte[] patch, PreviaDoPatch previa) =>
        Unico(await Operacao().ExecutarAsync(new OpcoesDeAplicarPatch(Projeto, patch, previa)));

    [Theory]
    [InlineData(DestinoDoPatch.PastaDeTrabalho, true, "")]
    [InlineData(DestinoDoPatch.PastaEStaging, true, "a.txt")]
    [InlineData(DestinoDoPatch.SoStaging, false, "a.txt")]
    public async Task Aplica_direto_no_destino_escolhido(DestinoDoPatch destino, bool mudaPasta, string noStaging)
    {
        var patch = PatchDe("a.txt", Base.Replace("l3\n", "l3 patch\n", StringComparison.Ordinal));
        var previa = await PreviaAsync(patch, destino);

        previa.Modo.Should().Be(ModoDoPatch.Direto);
        previa.Arquivos.Should().ContainSingle().Which.Should().Match<ArquivoDoPatch>(a => a.Caminho == "a.txt" && a.Adicoes == 1 && a.Remocoes == 1);
        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        File.ReadAllText(Arquivo("a.txt")).Contains("l3 patch", StringComparison.Ordinal).Should().Be(mudaPasta);
        Repo.Rodar("diff", "--cached", "--name-only").Should().Be(noStaging);
    }

    [Fact]
    public async Task Arquivo_novo_entra_e_o_diff_da_previa_mostra_o_resultado()
    {
        var patch = PatchDe("pasta/novo.txt", "x\ny\n");
        var previa = await PreviaAsync(patch);
        var arquivo = previa.Arquivos.Single();

        arquivo.Should().Match<ArquivoDoPatch>(a => a.Novo && a.Caminho == "pasta/novo.txt" && a.Adicoes == 2);
        var conteudo = await Leitor().ConteudoAsync(Repo.Caminho, patch, arquivo, DestinoDoPatch.PastaDeTrabalho);
        conteudo.Valor.Should().Match<ConteudoDoArquivoDoPatch>(c => c.Antes == null && !c.SoTrechos);
        Encoding.UTF8.GetString(conteudo.Valor.Depois!).Should().Be("x\ny\n");
        File.Exists(Arquivo("pasta/novo.txt")).Should().BeFalse("a prévia não mexe no repositório");

        (await AplicarAsync(patch, previa)).Situacao.Should().Be(Situacao.Ok);
        File.ReadAllText(Arquivo("pasta/novo.txt")).Should().Be("x\ny\n");
    }

    [Fact]
    public async Task Previa_mostra_o_arquivo_inteiro_com_o_patch_e_avisa_alteracao_local()
    {
        var patch = PatchDe("a.txt", Base.Replace("l9\n", "l9 patch\n", StringComparison.Ordinal));
        Escrever("a.txt", Base.Replace("l1\n", "l1 local\n", StringComparison.Ordinal));
        var previa = await PreviaAsync(patch);

        previa.Arquivos.Single().AlteradoLocalmente.Should().BeTrue();
        var conteudo = (await Leitor().ConteudoAsync(Repo.Caminho, patch, previa.Arquivos.Single(), DestinoDoPatch.PastaDeTrabalho)).Valor;
        Encoding.UTF8.GetString(conteudo.Depois!).Should().Be(Base.Replace("l1\n", "l1 local\n", StringComparison.Ordinal).Replace("l9\n", "l9 patch\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Conflito_em_tres_vias_resolvido_conclui_e_devolve_o_staging_no_destino_pasta()
    {
        var patch = PatchDe("a.txt", Base.Replace("l3\n", "l3 patch\n", StringComparison.Ordinal));
        Repo.Commitar("a.txt", Base.Replace("l3\n", "l3 outro\n", StringComparison.Ordinal), "Muda a mesma linha");
        var previa = await PreviaAsync(patch);
        previa.Modo.Should().Be(ModoDoPatch.TresVias);
        previa.Arquivos.Single().Encaixe.Should().Be(EncaixeDoArquivo.Conflito);
        (await PreviaAsync(patch, DestinoDoPatch.SoStaging)).Modo.Should().Be(ModoDoPatch.NaoEncaixa);

        string? operacao = null;
        Resolvedor.Decisao = conflito =>
        {
            operacao = conflito.Operacao;
            conflito.PermitePular.Should().BeFalse();
            File.Exists(Path.Combine(Repo.Caminho, ".git", AplicarPatch.MarcaDoConflito)).Should().BeTrue();
            Escrever("a.txt", Base.Replace("l3\n", "l3 resolvido\n", StringComparison.Ordinal));
            Repo.Rodar("add", "a.txt");
            return DecisaoDeConflito.Continuar;
        };
        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        operacao.Should().Be("Patch");
        File.ReadAllText(Arquivo("a.txt")).Should().Contain("l3 resolvido");
        Repo.Rodar("diff", "--cached", "--name-only").Should().BeEmpty();
        File.Exists(Path.Combine(Repo.Caminho, ".git", AplicarPatch.MarcaDoConflito)).Should().BeFalse();
        Directory.GetFiles(Repo.Caminho, "*.rej", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task Desfazer_no_conflito_volta_pasta_e_staging_como_estavam()
    {
        var patch = PatchDe("a.txt", Base.Replace("l3\n", "l3 patch\n", StringComparison.Ordinal) + "fim\n");
        Repo.Commitar("a.txt", Base.Replace("l3\n", "l3 outro\n", StringComparison.Ordinal), "Muda a mesma linha");
        var antes = File.ReadAllText(Arquivo("a.txt"));
        var previa = await PreviaAsync(patch, DestinoDoPatch.PastaEStaging);
        Resolvedor.Decisao = _ => DecisaoDeConflito.Abortar;

        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Erro);
        File.ReadAllText(Arquivo("a.txt")).Should().Be(antes);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
    }

    [Fact]
    public async Task Recusa_se_o_arquivo_mudou_depois_da_previa()
    {
        var patch = PatchDe("a.txt", Base.Replace("l3\n", "l3 patch\n", StringComparison.Ordinal));
        var previa = await PreviaAsync(patch);
        Escrever("a.txt", Base + "mudou depois\n");

        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Erro);
        File.ReadAllText(Arquivo("a.txt")).Should().Be(Base + "mudou depois\n");
    }

    // Commit com outro autor, format-patch dele e a branch volta para antes: o am refaz o commit.
    byte[] FormatPatch(string conteudo)
    {
        Escrever("a.txt", conteudo);
        Repo.Rodar("add", "a.txt");
        Repo.Rodar("commit", "--author=Maria Souza <maria@exemplo.com>", "-m", "Mensagem original do patch");
        var patch = Repo.Rodar("format-patch", "-1", "--stdout") + "\n";
        Repo.Rodar("reset", "-q", "--hard", "HEAD~1");
        return Encoding.UTF8.GetBytes(patch);
    }

    [Fact]
    public async Task Format_patch_vira_commit_com_autor_e_mensagem_originais()
    {
        var patch = FormatPatch(Base.Replace("l5\n", "l5 am\n", StringComparison.Ordinal));
        var antes = Repo.Rodar("rev-parse", "HEAD");
        var previa = await PreviaAsync(patch, comoCommit: true);

        previa.Commit.Should().Be(new CommitDoPatch("Maria Souza <maria@exemplo.com>", "Mensagem original do patch", 1));
        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        item.Dados!.Commits.Should().Be(1);
        Repo.Rodar("rev-parse", "HEAD~1").Should().Be(antes);
        Repo.Rodar("log", "-1", "--format=%an <%ae>|%s").Should().Be("Maria Souza <maria@exemplo.com>|Mensagem original do patch");
    }

    [Fact]
    public async Task Am_em_conflito_pausado_aparece_em_andamento_e_aborta_pelo_menu()
    {
        var patch = FormatPatch(Base.Replace("l3\n", "l3 am\n", StringComparison.Ordinal));
        Repo.Commitar("a.txt", Base.Replace("l3\n", "l3 outro\n", StringComparison.Ordinal), "Muda a mesma linha");
        var head = Repo.Rodar("rev-parse", "HEAD");
        var previa = await PreviaAsync(patch, comoCommit: true);
        previa.Modo.Should().Be(ModoDoPatch.TresVias);
        Resolvedor.Decisao = conflito =>
        {
            conflito.Operacao.Should().Be("git am");
            conflito.PermitePular.Should().BeTrue();
            return DecisaoDeConflito.Pausar;
        };

        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Aviso);
        OperacaoEmAndamento.Detectar(Repo.Caminho).Should().Be("git am em andamento");
        var andamento = await Consultas.OperacaoEmAndamentoAsync(Repo.Caminho);
        OperacoesEmAndamento.Tipo(andamento).Should().Be(TipoEmAndamento.Am);
        (await Leitor().AnalisarAsync(Repo.Caminho, patch, DestinoDoPatch.PastaDeTrabalho, false)).Valor.PodeAplicar.Should().BeFalse();

        var abortar = await new ControlarOperacaoEmAndamento(Projetos, Dialogos, Progresso, GitExec, Consultas)
            .ExecutarAsync(new PedidoDeControle(Projeto, PassoDaOperacao.Abortar, JaConfirmado: true));
        abortar.Valor.Itens.Single().Resultado.Situacao.Should().Be(Situacao.Ok);
        (await Consultas.OperacaoEmAndamentoAsync(Repo.Caminho)).Should().BeEmpty();
        Repo.Rodar("rev-parse", "HEAD").Should().Be(head);
    }

    [Fact]
    public async Task Am_em_conflito_resolvido_continua_e_cria_o_commit()
    {
        var patch = FormatPatch(Base.Replace("l3\n", "l3 am\n", StringComparison.Ordinal));
        Repo.Commitar("a.txt", Base.Replace("l3\n", "l3 outro\n", StringComparison.Ordinal), "Muda a mesma linha");
        var previa = await PreviaAsync(patch, comoCommit: true);
        Resolvedor.Decisao = _ =>
        {
            Escrever("a.txt", Base.Replace("l3\n", "l3 juntos\n", StringComparison.Ordinal));
            Repo.Rodar("add", "a.txt");
            return DecisaoDeConflito.Continuar;
        };

        var item = await AplicarAsync(patch, previa);

        item.Situacao.Should().Be(Situacao.Ok, item.Mensagem);
        Repo.Rodar("log", "-1", "--format=%an|%s").Should().Be("Maria Souza|Mensagem original do patch");
        File.ReadAllText(Arquivo("a.txt")).Should().Contain("l3 juntos");
        (await Consultas.OperacaoEmAndamentoAsync(Repo.Caminho)).Should().BeEmpty();
    }
}
