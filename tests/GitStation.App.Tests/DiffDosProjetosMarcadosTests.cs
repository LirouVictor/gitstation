using System.IO;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Comandos;
using GitStation.Core.Configuracoes;
using GitStation.Core.Repos;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class DiffDosProjetosMarcadosTests
{
    [Fact]
    public void Menu_mais_oferece_o_diff_quando_ha_projetos_marcados()
    {
        var projetos = new ProjetosEmMemoria([new Projeto("Core", "C:/core"), new Projeto("Web", "C:/web")]);
        using var servicos = new ServiceCollection().BuildServiceProvider();
        using var coordenador = new CoordenadorDeOperacoes(new ExecutorDeOperacoes(), new());
        var catalogo = new CatalogoDeComandos();
        new ComandosDoProjetoModulo(servicos, projetos, coordenador).Registrar(catalogo);

        const string id = ComandosDoProjetoModulo.IdDoDiffDosMarcados;
        BarraDeAcoesViewModel.Definicoes.Single(d => d.Texto == "Mais").IdsDoMenu.Should().Contain(id);
        var comando = catalogo.Obter(id)!;
        comando.PodeExecutar().Should().BeFalse();
        foreach (var projeto in projetos.Todos) projetos.Marcar(projeto.Caminho, true);
        comando.PodeExecutar().Should().BeTrue();
    }

    [Fact]
    public async Task WinMerge_verifica_as_alteracoes_de_cada_projeto_marcado()
    {
        using var core = RepositorioDescartavel.Criar();
        using var web = RepositorioDescartavel.Criar();
        var projetos = new ProjetosEmMemoria([core.ComoProjeto("Core"), web.ComoProjeto("Web"), new Projeto("Outro", "C:/outro")]);
        projetos.Marcar(core.Caminho, true);
        projetos.Marcar(web.Caminho, true);
        var pasta = new PastaDeDados(Path.Combine(core.Raiz, "dados"));
        using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), pasta);
        var config = servicos.GetRequiredService<ServicoDeConfiguracoes>();
        var exe = Path.Combine(core.Raiz, "WinMergeU.exe");
        File.WriteAllText(exe, "");
        config.Salvar(config.Atual with
        {
            Git = config.Atual.Git with { FerramentaDeDiff = FerramentasDeDiff.WinMerge },
            Caminhos = config.Atual.Caminhos with { WinMerge = exe },
        }).EhOk.Should().BeTrue();

        var acoes = servicos.GetRequiredService<AcoesGit>();
        var avisos = new List<string>();
        acoes.Aviso += (titulo, mensagem, _) => avisos.Add($"{titulo}: {mensagem}");
        var doProjeto = new AcoesDoProjeto(projetos, servicos.GetRequiredService<CoordenadorDeOperacoes>(), new CatalogoDeComandos(),
            acoes, new(), new DialogosFalsos(), config, null!, null!, servicos.GetRequiredService<IGit>(),
            null!, null!, null!, null!, null!, null!, null!);

        await doProjeto.VerDiffDosMarcadosAsync();

        avisos.Should().BeEquivalentTo("Ver diff: Core: nenhum arquivo versionado alterado.", "Ver diff: Web: nenhum arquivo versionado alterado.");
    }

    [Fact]
    public void Abas_separam_as_alteracoes_e_lembram_o_arquivo_de_cada_projeto()
    {
        using var core = RepositorioDescartavel.Criar();
        using var web = RepositorioDescartavel.Criar();
        File.WriteAllBytes(Path.Combine(core.Caminho, "a-core.bin"), [1, 0, 2]);
        File.WriteAllBytes(Path.Combine(core.Caminho, "b-core.bin"), [3, 0, 4]);
        web.Commitar("web.bin", "original", "Arquivo rastreado");
        File.WriteAllBytes(Path.Combine(web.Caminho, "web.bin"), [5, 0, 6]);

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar()))
                .CriarDosProjetosMarcados([core.ComoProjeto() with { Nome = "Core" }, web.ComoProjeto() with { Nome = "Web" }]);
            janela.ShowActivated = false;
            janela.ShowInTaskbar = false;
            try
            {
                janela.Show();
                var lista = janela.ListaDeArquivos;
                await EsperarArquivoAsync(janela, "a-core.bin");
                lista.Total.Should().Be(2);
                lista.PermiteDescartar.Should().BeTrue("as ações da janela de um projeto valem em cada aba");
                lista.MarcarArquivosNovos();
                lista.Marcados.Should().HaveCount(2);
                lista.Selecionar("b-core.bin");

                janela.AbasDosProjetos.SelectedIndex = 1;
                await EsperarArquivoAsync(janela, "web.bin");
                lista.Total.Should().Be(1);
                lista.Marcados.Should().BeEmpty("a marcação é do projeto da aba");

                // Descartar… age só na aba aberta: o rastreado da Web volta ao commit e os novos do Core ficam.
                lista.AlternarTodos();
                await janela.DescartarAsync(lista.Marcados, new DialogosFalsos { RespostaDaConfirmacao = true });
                File.ReadAllText(Path.Combine(web.Caminho, "web.bin")).Should().Be("original");
                File.Exists(Path.Combine(core.Caminho, "a-core.bin")).Should().BeTrue();
                lista.Total.Should().Be(0);

                janela.AbasDosProjetos.SelectedIndex = 0;
                await EsperarArquivoAsync(janela, "b-core.bin");
                lista.Total.Should().Be(2);
                File.Exists(Path.Combine(core.Caminho, "b-core.bin")).Should().BeTrue();
            }
            finally { janela.Close(); }
        });
    }

    static async Task EsperarArquivoAsync(JanelaDiff janela, string caminho)
    {
        using var tempo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (janela.ListaDeArquivos.Selecionado?.Caminho != caminho || janela.Previa.Mensagem != PainelPrevia.Motivo(SemTexto.Binario))
            await Task.Delay(20, tempo.Token);
    }
}
