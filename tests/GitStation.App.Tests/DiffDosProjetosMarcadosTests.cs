using System.IO;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Comandos;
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
    public void Abas_separam_as_alteracoes_e_lembram_o_arquivo_de_cada_projeto()
    {
        using var core = RepositorioDescartavel.Criar();
        using var web = RepositorioDescartavel.Criar();
        File.WriteAllBytes(Path.Combine(core.Caminho, "a-core.bin"), [1, 0, 2]);
        File.WriteAllBytes(Path.Combine(core.Caminho, "b-core.bin"), [3, 0, 4]);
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
                lista.PermiteDescartar.Should().BeFalse();
                lista.Selecionar("b-core.bin");

                janela.AbasDosProjetos.SelectedIndex = 1;
                await EsperarArquivoAsync(janela, "web.bin");
                lista.Total.Should().Be(1);

                janela.AbasDosProjetos.SelectedIndex = 0;
                await EsperarArquivoAsync(janela, "b-core.bin");
                lista.Total.Should().Be(2);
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
