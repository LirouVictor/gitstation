using GitStation.App.Controles;
using GitStation.Core.Comandos;

namespace GitStation.App.Tests;

public class BuscaDeComandosTests
{
    static Comando Novo(string id, string texto, string grupo = "Git", Func<bool>? habilitado = null) =>
        new(id, texto, _ => Task.CompletedTask, Grupo: grupo, Habilitado: habilitado);

    static readonly IComando[] _comandos =
    [
        Novo("config", "Configurações", "Geral"),
        Novo("renomear", "Renomear branch"),
        Novo("nova", "Branch nova"),
        Novo("diario", "Diário de trabalho", "Dev", () => false),
        Novo("desfazer", "Desfazer commit", habilitado: () => false),
    ];

    static IReadOnlyList<ItemDaPaleta> Buscar(string? texto) => BuscaDeComandos.Filtrar(_comandos, texto);

    [Theory]
    [InlineData("configuracoes")]
    [InlineData("CONFIGURAÇÕES")]
    [InlineData("confíguracões")]
    public void Ignora_acento_e_caixa(string busca) =>
        Buscar(busca).Should().ContainSingle().Which.Comando.Id.Should().Be("config");

    [Fact]
    public void Todas_as_palavras_precisam_casar_em_qualquer_ordem()
    {
        Buscar("nova branch").Should().ContainSingle().Which.Comando.Id.Should().Be("nova");
        Buscar("branch inexistente").Should().BeEmpty();
    }

    [Fact]
    public void Busca_tambem_no_grupo() => Buscar("git nova").Should().ContainSingle();

    [Fact]
    public void Quem_comeca_com_a_busca_vem_primeiro() => Buscar("branch")[0].Comando.Id.Should().Be("nova");

    [Fact]
    public void Busca_vazia_lista_tudo_com_os_bloqueados_no_fim()
    {
        var itens = Buscar("  ");

        itens.Should().HaveCount(5);
        itens.TakeLast(2).Should().OnlyContain(i => i.Bloqueado);
    }

    [Fact]
    public void Sem_busca_os_temas_ficam_depois_das_acoes_de_git()
    {
        IComando[] comandos = [Novo("tema.escuro", "Tema: Escuro", "Tema"), Novo("git.fetch", "Fetch", "Git"), Novo("projeto.diff", "Ver diff", "Projeto")];

        BuscaDeComandos.Filtrar(comandos, "").Select(i => i.Comando.Id).Should().Equal("git.fetch", "projeto.diff", "tema.escuro");
    }

    [Fact]
    public void Comando_que_nao_pode_executar_agora_tambem_fica_bloqueado() =>
        Buscar("desfazer")[0].Motivo.Should().Be("Indisponível no momento");
}
