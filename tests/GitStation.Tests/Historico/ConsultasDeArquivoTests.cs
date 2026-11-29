using System.Text;
using GitStation.Core.Diff;
using GitStation.Core.Historico;

namespace GitStation.Tests.Historico;

/// <summary>Blame e histórico do arquivo do Explorador: blocos por commit, mensagens inteiras, renomes e +/-.</summary>
public sealed class ConsultasDeArquivoTests
{
    const string Incremental =
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb 3 3 2\n" +
        "author Bia\nauthor-mail <bia@exemplo.com>\nauthor-time 1700000000\nauthor-tz -0300\nsummary Segundo\n" +
        "previous aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa a.txt\nfilename a.txt\n" +
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa 1 1 2\n" +
        "author Ana\nauthor-mail <ana@exemplo.com>\nauthor-time 1600000000\nauthor-tz +0000\nsummary Primeiro\nboundary\nfilename velho.txt\n" +
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa 5 5 1\nfilename velho.txt\n" +
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb 5 6 1\nfilename a.txt\n" +
        "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb 7 7 1\nfilename a.txt\n";

    [Fact]
    public void Blame_incremental_vira_blocos_em_ordem_e_junta_trechos_seguidos_do_mesmo_commit()
    {
        var blocos = LeitorDeBlame.Ler(Incremental);

        blocos.Select(b => (b.Inicio, b.Fim, b.Commit.Resumo)).Should().Equal(
            (1, 2, "Primeiro"), (3, 4, "Segundo"), (5, 5, "Primeiro"), (6, 7, "Segundo"));
        var segundo = blocos[1].Commit;
        segundo.Autor.Should().Be("Bia");
        segundo.Email.Should().Be("bia@exemplo.com");
        segundo.Data.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1700000000));
        segundo.Data.Offset.Should().Be(TimeSpan.FromHours(-3));
        blocos[0].Commit.Caminho.Should().Be("velho.txt", "o nome do arquivo naquele commit (antes do renome)");
    }

    [Fact]
    public void Idade_vai_de_0_no_commit_mais_novo_a_1_no_mais_velho()
    {
        var blame = new BlameDoArquivo("a.txt", "HEAD", [], LeitorDeBlame.Ler(Incremental), new Dictionary<string, string>());
        var idades = blame.Idades();
        idades[new string('b', 40)].Should().Be(0);
        idades[new string('a', 40)].Should().Be(1);
    }

    [Fact]
    public void Data_relativa_em_portugues()
    {
        var agora = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        DataRelativa.Texto(agora.AddSeconds(-20), agora).Should().Be("agora");
        DataRelativa.Texto(agora.AddMinutes(-5), agora).Should().Be("há 5 min");
        DataRelativa.Texto(agora.AddHours(-3), agora).Should().Be("há 3 h");
        DataRelativa.Texto(agora.AddDays(-1), agora).Should().Be("ontem");
        DataRelativa.Texto(agora.AddDays(-4), agora).Should().Be("há 4 dias");
        DataRelativa.Texto(agora.AddDays(-14), agora).Should().Be("há 2 semanas");
        DataRelativa.Texto(agora.AddDays(-40), agora).Should().Be("há 1 mês");
        DataRelativa.Texto(agora.AddDays(-200), agora).Should().Be("há 6 meses");
        DataRelativa.Texto(agora.AddDays(-800), agora).Should().Be("há 2 anos");
    }

    [Fact]
    public async Task Blame_traz_o_conteudo_os_blocos_e_a_mensagem_inteira()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("src/Pedido.java", "class Pedido {\n  int total;\n}\n", "Cria o pedido\n\nCorpo da mensagem com detalhes.");
        repo.Commitar("src/Pedido.java", "class Pedido {\n  int total;\n  String cliente;\n}\n", "Cliente no pedido");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var blame = (await git.BlameAsync(repo.Caminho, "HEAD", "src/Pedido.java")).Valor;

        Encoding.UTF8.GetString(blame.Conteudo).Should().Contain("String cliente;");
        blame.Blocos.Select(b => (b.Inicio, b.Fim, b.Commit.Resumo)).Should().Equal(
            (1, 2, "Cria o pedido"), (3, 3, "Cliente no pedido"), (4, 4, "Cria o pedido"));
        blame.Mensagem(blame.Blocos[0].Commit).Should().Be("Cria o pedido\n\nCorpo da mensagem com detalhes.");
        blame.Blocos[0].Commit.Autor.Should().NotBeEmpty();
        (await git.BlameAsync(repo.Caminho, "HEAD", "nao-existe.txt")).EhOk.Should().BeFalse();
    }

    [Fact]
    public async Task Historico_do_arquivo_segue_renome_e_traz_linhas_adicionadas_e_removidas()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("velho.txt", "um\ndois\ntres\n", "Cria");
        repo.Commitar("velho.txt", "um\ndois mudou\ntres\nquatro\n", "Edita");
        repo.Rodar("mv", "velho.txt", "novo.txt");
        repo.Commitar("novo.txt", "um\ndois mudou\ntres\nquatro\ncinco\n", "Renomeia");
        repo.Commitar("outro.txt", "x\n", "Outro arquivo");
        var git = new ExploradorGit(GitDeTeste.Criar());

        var historico = (await git.HistoricoDoArquivoAsync(repo.Caminho, "HEAD", "novo.txt")).Valor;

        historico.Select(c => c.Assunto).Should().Equal("Renomeia", "Edita", "Cria");
        var renome = historico[0];
        renome.Caminho.Should().Be("novo.txt");
        renome.CaminhoAnterior.Should().Be("velho.txt");
        renome.Status.Should().Be('R');
        (renome.Adicionadas, renome.Removidas).Should().Be((1, 0));
        historico[1].Caminho.Should().Be("velho.txt");
        historico[1].CaminhoAnterior.Should().BeNull();
        (historico[1].Adicionadas, historico[1].Removidas).Should().Be((2, 1));
        historico[2].Status.Should().Be('A');
        (historico[2].Adicionadas, historico[2].Removidas).Should().Be((3, 0));

        // O diff do renome compara o nome antigo no pai com o novo no commit.
        var diff = (await new ServicoDiff(GitDeTeste.Criar()).MontarRevisoesAsync(repo.Caminho,
            new ArquivoAlterado("novo.txt", TipoAlteracao.Renomeado, "velho.txt"), new RevisoesDoDiff(renome.Hash))).Valor;
        diff.Esquerda.Should().NotBeNull();
        diff.Direita.Should().NotBeNull();
    }
}
