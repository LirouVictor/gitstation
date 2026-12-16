using GitStation.Core.Operacoes.Stash;

namespace GitStation.Tests.NucleoGit;

public sealed class StashTests : NucleoGitBase
{
    StashEmLote Operacao() => new(Projetos, Dialogos, Progresso, GitExec, Consultas);

    OpcoesDeStash Opcoes(string nome, bool naoVersionados = false) => new([new ItemDeStash(Projeto, nome)], naoVersionados);

    [Fact]
    public async Task Fechar_sem_resolver_mantem_conflito_e_nao_reaplica_em_nova_tentativa()
    {
        Escrever("README.md", "stash\n");
        await Operacao().ExecutarAsync(Opcoes("conflito"));
        Repo.Commitar("README.md", "atual\n", "mudança local");
        var pop = new StashPopEmLote(Projetos, Dialogos, Progresso, GitExec);
        var entradas = await pop.ListarAsync([Projeto]);
        var aberturas = 0;
        var opcoes = new OpcoesDeStashPop(entradas)
        {
            AbrirConflitosAsync = _ => { aberturas++; return Task.CompletedTask; },
        };

        Unico(await pop.ExecutarAsync(opcoes)).Situacao.Should().Be(Situacao.Erro);
        var conflito = Repo.Rodar("ls-files", "-u");
        conflito.Should().NotBeEmpty();
        var segunda = Unico(await pop.ExecutarAsync(opcoes));
        segunda.Situacao.Should().Be(Situacao.Aviso);
        segunda.Dados!.Aplicados.Should().Be(0);
        aberturas.Should().Be(2);
        Repo.Rodar("ls-files", "-u").Should().Be(conflito);
        Repo.Rodar("rev-parse", "refs/stash").Should().Be(entradas.Single().Hash);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Conflito_abre_resolvedor_preserva_stash_e_revalida_descarte(bool manter)
    {
        Escrever("README.md", "stash\n");
        await Operacao().ExecutarAsync(Opcoes("conflito"));
        Repo.Commitar("README.md", "atual\n", "mudança na branch");
        var pop = new StashPopEmLote(Projetos, Dialogos, Progresso, GitExec);
        var entrada = (await pop.ListarAsync([Projeto])).Single();
        var aberturas = 0;
        var resultado = Unico(await pop.ExecutarAsync(new([entrada], manter)
        {
            AbrirConflitosAsync = async projeto =>
            {
                aberturas++;
                var estado = await new GitStation.Core.Estado.LeitorDeEstado(GitExec).LerAsync(projeto);
                estado.Conflitos.Should().Be(1);
                estado.Operacao.Should().BeEmpty();
                var diff = new GitStation.Core.Diff.ServicoDiff(GitExec);
                var arquivo = (await diff.ListarAsync(projeto.Caminho)).Valor.Single();
                arquivo.Tipo.Should().Be(GitStation.Core.Diff.TipoAlteracao.EmConflito);
                Escrever("README.md", "edição posterior\n");
                (await diff.DescartarAsync(projeto.Caminho, arquivo)).EhOk.Should().BeFalse();
                File.ReadAllText(Arquivo("README.md")).Should().Be("edição posterior\n");
                arquivo = (await diff.ListarAsync(projeto.Caminho)).Valor.Single();
                (await diff.DescartarAsync(projeto.Caminho, arquivo)).EhOk.Should().BeTrue();
            },
        }));
        aberturas.Should().Be(1);
        resultado.Situacao.Should().Be(Situacao.Aviso);
        Repo.Rodar("rev-parse", "refs/stash").Should().Be(entrada.Hash);
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
        File.ReadAllText(Arquivo("README.md")).Should().Be("atual\n");
    }

    [Fact]
    public async Task Previa_so_lista_projetos_com_alteracoes()
    {
        var limpo = Operacao();
        (await limpo.ListarPendenciasAsync([Projeto])).Should().BeEmpty();

        Escrever("README.md", "mod\n");
        Escrever("novo.txt", "n\n");

        var pendencias = await limpo.ListarPendenciasAsync([Projeto]);
        pendencias.Single().Branch.Should().Be("main");
        pendencias.Single().Arquivos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Stash_com_nome_guarda_o_versionado_e_deixa_o_novo()
    {
        Escrever("README.md", "mod\n");
        Escrever("novo.txt", "n\n");

        var item = Unico(await Operacao().ExecutarAsync(Opcoes("VENDAS-1 wip")));

        item.Situacao.Should().Be(Situacao.Ok);
        Repo.Rodar("stash", "list").Should().Contain("VENDAS-1 wip");
        Repo.Rodar("status", "--short").Should().Be("?? novo.txt");
    }

    [Fact]
    public async Task So_arquivo_novo_sem_a_opcao_avisa_que_nada_foi_guardado()
    {
        Escrever("novo.txt", "n\n");

        var item = Unico(await Operacao().ExecutarAsync(Opcoes("so novo")));

        item.Situacao.Should().Be(Situacao.Aviso);
        item.Mensagem.Should().Contain("nada guardado");
    }

    [Fact]
    public async Task Com_a_opcao_o_arquivo_novo_tambem_e_guardado()
    {
        Escrever("novo.txt", "n\n");

        await Operacao().ExecutarAsync(Opcoes("geral", naoVersionados: true));

        Repo.Rodar("stash", "list").Should().Contain("geral");
        Repo.Rodar("status", "--short").Should().BeEmpty();
    }

    [Fact]
    public async Task Nome_vazio_pula_o_projeto()
    {
        Escrever("README.md", "mod\n");

        var item = Unico(await Operacao().ExecutarAsync(Opcoes("  ")));

        item.Mensagem.Should().Contain("pulado");
        Repo.Rodar("stash", "list").Should().BeEmpty();
    }

    [Fact]
    public async Task Previa_do_stash_inclui_arquivo_novo_e_apply_preserva_o_hash()
    {
        Escrever("README.md", "mod\n");
        Escrever("ação.txt", "novo\n");
        await Operacao().ExecutarAsync(Opcoes("previa", naoVersionados: true));
        var operacao = new StashPopEmLote(Projetos, Dialogos, Progresso, GitExec);
        var entrada = (await operacao.ListarAsync([Projeto])).Should().ContainSingle().Which;

        var previa = (await operacao.VerArquivosAsync(entrada)).Valor;
        previa.Select(a => a.Caminho).Should().BeEquivalentTo(["README.md", "ação.txt"]);
        var diff = new GitStation.Core.Diff.ServicoDiff(GitExec);
        var revisoes = new GitStation.Core.Diff.RevisoesDoDiff(entrada.Hash, Stash: true);
        (await diff.ListarRevisoesAsync(Repo.Caminho, revisoes)).Valor.Should().BeEquivalentTo(previa);
        var novo = previa.Single(a => a.Caminho == "ação.txt");
        var modelo = (await diff.MontarRevisoesAsync(Repo.Caminho, novo, revisoes)).Valor;
        modelo.Esquerda.Should().BeNull();
        modelo.Direita!.Linhas.Should().Contain("novo");
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();

        Unico(await operacao.ExecutarAsync(new([entrada], Manter: true))).Situacao.Should().Be(Situacao.Ok);
        File.ReadAllText(Arquivo("ação.txt")).Should().Be("novo\n");
        Repo.Rodar("rev-parse", "refs/stash").Should().Be(entrada.Hash);
    }

    [Fact]
    public async Task Excluir_stash_reencontra_hash_depois_de_mudar_a_lista_sem_aplicar()
    {
        Escrever("README.md", "primeiro\n");
        await Operacao().ExecutarAsync(Opcoes("primeiro"));
        var operacao = new StashPopEmLote(Projetos, Dialogos, Progresso, GitExec);
        var primeiro = (await operacao.ListarAsync([Projeto])).Should().ContainSingle().Which;
        Escrever("README.md", "segundo\n");
        await Operacao().ExecutarAsync(Opcoes("segundo"));

        (await operacao.ExcluirAsync(primeiro)).EhOk.Should().BeTrue();
        (await operacao.ListarAsync([Projeto])).Should().ContainSingle().Which.Mensagem.Should().Contain("segundo");
        Repo.Rodar("status", "--porcelain").Should().BeEmpty();
        (await operacao.ExcluirAsync(primeiro)).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Stash_pop_devolve_e_remove_da_lista_e_apply_mantem()
    {
        Escrever("README.md", "mod\n");
        await Operacao().ExecutarAsync(Opcoes("um"));
        var pop = new StashPopEmLote(Projetos, Dialogos, Progresso, GitExec);

        var entradas = await pop.ListarAsync([Projeto]);
        var apply = Unico(await pop.ExecutarAsync(new OpcoesDeStashPop(entradas, Manter: true)));

        apply.Mensagem.Should().Contain("mantidos na lista");
        File.ReadAllText(Arquivo("README.md")).Should().Be("mod\n");
        Repo.Rodar("stash", "list").Should().NotBeEmpty();

        Repo.Rodar("checkout", "--", "README.md");
        Unico(await pop.ExecutarAsync(new OpcoesDeStashPop(entradas)));

        File.ReadAllText(Arquivo("README.md")).Should().Be("mod\n");
        Repo.Rodar("stash", "list").Should().BeEmpty();
    }
}
