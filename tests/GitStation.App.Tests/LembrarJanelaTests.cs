using System.IO;
using System.Windows;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;

namespace GitStation.App.Tests;

public class LembrarJanelaTests
{
    static readonly Rect _principal = new(0, 0, 1360, 728);
    static readonly Rect _aDireita = new(1360, 0, 1920, 1040);
    static readonly Size _semMinimo = new(0, 0);

    [Fact]
    public void Posicao_salva_volta_igual_pelo_arquivo_de_preferencias()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "gitstation-lembrar-" + Guid.NewGuid().ToString("N"));
        try
        {
            var armazenamento = new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(pasta), PreferenciasDaJanela.Nome, padrao: () => new PreferenciasDaJanela());
            var salva = new PosicaoDeJanela(120, 40, 1100, 650, Maximizada: true);
            armazenamento.Salvar(new PreferenciasDaJanela { Janelas = new Dictionary<string, PosicaoDeJanela> { ["JanelaCherryPick"] = salva } });

            var lida = armazenamento.Carregar().ValorOu(new PreferenciasDaJanela());

            lida.Janelas.Should().ContainKey("JanelaCherryPick").WhoseValue.Should().Be(salva);
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);
        }
    }

    [Fact]
    public void Arquivo_antigo_sem_janelas_carrega_sem_posicoes() =>
        new PreferenciasDaJanela().Janelas.Should().BeNull();

    [Fact]
    public void Maximizada_guarda_o_retangulo_normal_e_a_maximizacao()
    {
        var posicao = LembrarJanela.Capturar(new Rect(100, 50, 900, 600), WindowState.Maximized, maximizadaAntesDeMinimizar: false);

        posicao.Should().Be(new PosicaoDeJanela(100, 50, 900, 600, Maximizada: true));
    }

    [Fact]
    public void Minimizada_nunca_e_gravada_como_minimizada_e_volta_como_estava_antes()
    {
        LembrarJanela.Capturar(new Rect(100, 50, 900, 600), WindowState.Minimized, maximizadaAntesDeMinimizar: true)!
            .Maximizada.Should().BeTrue();
        LembrarJanela.Capturar(new Rect(100, 50, 900, 600), WindowState.Minimized, maximizadaAntesDeMinimizar: false)!
            .Maximizada.Should().BeFalse();
    }

    [Fact]
    public void Retangulo_vazio_ou_invalido_nao_e_gravado()
    {
        LembrarJanela.Capturar(Rect.Empty, WindowState.Normal, false).Should().BeNull();
        LembrarJanela.Capturar(new Rect(double.NaN, 0, 800, 600), WindowState.Normal, false).Should().BeNull();
    }

    [Fact]
    public void Posicao_em_monitor_presente_e_mantida()
    {
        var salva = new PosicaoDeJanela(200, 100, 900, 500);

        LembrarJanela.Posicionar(salva, [_principal, _aDireita], _semMinimo).Should().Be(new Rect(200, 100, 900, 500));
    }

    [Fact]
    public void Maximizada_no_monitor_secundario_volta_para_ele()
    {
        var salva = new PosicaoDeJanela(1500, 80, 1200, 800, Maximizada: true);

        var destino = LembrarJanela.Posicionar(salva, [_principal, _aDireita], _semMinimo);

        _aDireita.Contains(destino!.Value).Should().BeTrue();
    }

    [Fact]
    public void Monitor_desconectado_centraliza_no_principal_com_tamanho_limitado_a_area()
    {
        var salva = new PosicaoDeJanela(1500, 80, 1800, 1000);

        var destino = LembrarJanela.Posicionar(salva, [_principal], _semMinimo);

        destino.Should().Be(new Rect(0, 0, 1360, 728));
    }

    [Fact]
    public void Monitor_desconectado_com_janela_menor_que_a_tela_abre_centralizada()
    {
        var destino = LembrarJanela.Posicionar(new PosicaoDeJanela(2000, 300, 800, 500), [_principal], _semMinimo);

        destino.Should().Be(new Rect(280, 114, 800, 500));
    }

    [Fact]
    public void Barra_de_titulo_acima_da_tela_nao_vale_e_a_janela_e_trazida_para_dentro()
    {
        var destino = LembrarJanela.Posicionar(new PosicaoDeJanela(100, -400, 800, 600), [_principal], _semMinimo);

        _principal.Contains(destino!.Value).Should().BeTrue();
        destino.Value.Size.Should().Be(new Size(800, 600));
    }

    [Fact]
    public void Resolucao_menor_encolhe_a_janela_sem_passar_do_minimo_dela()
    {
        var salva = new PosicaoDeJanela(0, 0, 1900, 1000);

        var destino = LembrarJanela.Posicionar(salva, [_principal], new Size(760, 520));

        destino.Should().Be(new Rect(0, 0, 1360, 728));
        LembrarJanela.Posicionar(new PosicaoDeJanela(10, 10, 300, 200), [_principal], new Size(760, 520))!.Value.Size
            .Should().Be(new Size(760, 520));
    }

    [Fact]
    public void Sem_monitores_fica_a_posicao_padrao_da_janela() =>
        LembrarJanela.Posicionar(new PosicaoDeJanela(0, 0, 800, 600), [], _semMinimo).Should().BeNull();

    [Fact]
    public void Posicao_de_teste_fora_da_tela_nao_conta_como_na_tela() =>
        LembrarJanela.NaTela(new Rect(JanelasForaDaTela.Posicao, JanelasForaDaTela.Posicao, 1000, 700), [_principal, _aDireita]).Should().BeFalse();
}
