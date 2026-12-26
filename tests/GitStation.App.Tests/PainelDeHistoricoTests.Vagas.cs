using System.Windows.Threading;
using GitStation.App.Modulos.CherryPick;

namespace GitStation.App.Tests;

/// <summary>Quantas leituras a fila deixa em curso antes e depois de o painel ativo publicar a visão.</summary>
public sealed partial class PainelDeHistoricoTests
{
    [Fact]
    public void Terceira_vaga_abre_quando_o_painel_ativo_publica_sem_esperar_o_mapa_dele()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            modelo.PainelAtual = paineis[2];
            git.ProjetoComMapaRetido = paineis[2].Projeto.Caminho;
            var carga = modelo.CarregarAsync();
            await EsperarInicioAsync(git, paineis[2], paineis[0]);
            await SemLeituraNovaAsync(git, 2);

            git.Liberar(paineis[2].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[1]);
            paineis[2].Visao.Should().NotBeNull();
            paineis[2].Mapa.Should().BeNull();
            await SemLeituraNovaAsync(git, 3);

            git.LiberarTodos();
            await carga.WaitAsync(PrazoDaCarga);
            paineis.Should().OnlyContain(painel => painel.Visao != null && painel.Mapa != null);
        });
    }

    [Fact]
    public void Falha_do_painel_ativo_nao_prende_a_fila_em_duas_vagas()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            modelo.PainelAtual = paineis[2];
            var carga = modelo.CarregarAsync();
            await EsperarInicioAsync(git, paineis[2], paineis[0]);

            git.Falhar(paineis[2].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[1], paineis[3]);
            await SemLeituraNovaAsync(git, 4);

            git.LiberarTodos();
            await carga.WaitAsync(PrazoDaCarga);
            paineis[2].Status.Should().Be("Falha sintética no histórico");
            paineis.Where(painel => painel != paineis[2]).Should().OnlyContain(painel => painel.Visao != null);
        });
    }

    [Fact]
    public void Aba_nova_sem_visao_pega_a_proxima_vaga_e_segura_as_outras_ate_publicar()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            var carga = modelo.CarregarAsync();
            await EsperarInicioAsync(git, paineis[0], paineis[1]);
            git.Liberar(paineis[0].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[2], paineis[3]);

            modelo.PainelAtual = paineis[7];
            await SemLeituraNovaAsync(git, 4);
            git.Liberar(paineis[1].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[7]);
            git.Liberar(paineis[2].Projeto.Caminho);
            await EsperarAsync(() => paineis[2].Mapa is not null);
            await SemLeituraNovaAsync(git, 5);

            git.Liberar(paineis[7].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[4], paineis[5]);
            await SemLeituraNovaAsync(git, 7);
            git.LiberarTodos();
            await carga.WaitAsync(PrazoDaCarga);
        }, paineis: 8);
    }

    [Fact]
    public void Recarga_espera_a_visao_nova_do_painel_ativo_e_nao_a_que_ja_estava_na_tela()
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            modelo.PainelAtual = paineis[2];
            var primeira = modelo.CarregarAsync();
            for (var i = 0; i < paineis.Count; i++) git.Liberar(await git.ProximoAsync());
            await primeira.WaitAsync(PrazoDaCarga);

            var recarga = modelo.CarregarAsync();
            await EsperarInicioAsync(git, paineis[2], paineis[0]);
            paineis[2].Visao.Should().NotBeNull("a visão anterior fica na tela durante a recarga");
            await SemLeituraNovaAsync(git, 7);
            git.Liberar(paineis[2].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[1], paineis[3]);
            await SemLeituraNovaAsync(git, 9);

            git.LiberarTodos();
            await recarga.WaitAsync(PrazoDaCarga);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fechar_ou_substituir_com_tres_leituras_cancela_todas_e_as_que_aguardam(bool fechar)
    {
        ComCargaControlada(async (modelo, git) =>
        {
            var paineis = modelo.Paineis;
            var carga = modelo.CarregarAsync();
            await EsperarInicioAsync(git, paineis[0], paineis[1]);
            git.Liberar(paineis[0].Projeto.Caminho);
            await EsperarInicioAsync(git, paineis[2], paineis[3]);

            if (fechar) modelo.Dispose();
            else modelo.ConsultarProjetos([paineis[4].Projeto]);
            await carga.WaitAsync(PrazoDaCarga);

            git.Lidos.Should().Be(4);
            git.Cancelados.Should().Be(3);
            paineis.Should().OnlyContain(painel => painel.Visao == null);
            if (fechar) return;
            git.LiberarTodos();
            await modelo.CarregarAsync().WaitAsync(PrazoDaCarga);
            modelo.PainelAtual!.Visao.Should().NotBeNull();
        });
    }

    static async Task EsperarInicioAsync(GitComCargaControlada git, params PainelDeHistorico[] esperados)
    {
        var iniciados = new List<string>();
        while (iniciados.Count < esperados.Length) iniciados.Add(await git.ProximoAsync());
        iniciados.Should().BeEquivalentTo(esperados.Select(painel => painel.Projeto.Caminho));
    }

    // As leituras começam no pool: dá tempo a uma leitura indevida de aparecer.
    static async Task SemLeituraNovaAsync(GitComCargaControlada git, int lidas)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        await Task.Delay(100);
        git.Lidos.Should().Be(lidas);
    }
}
