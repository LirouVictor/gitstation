using GitStation.App.Controles;

namespace GitStation.App.Tests;

public class CalculoDaBarraTests
{
    static readonly double[] _completas = [100, 100, 100];
    static readonly double[] _compactas = [40, 40, 40];

    static LayoutDaBarra Calcular(double largura) => CalculoDaBarra.Calcular(_completas, _compactas, largura, 32, 6);

    [Fact]
    public void Cabendo_com_texto_divide_a_sobra_e_encosta_na_borda()
    {
        var layout = Calcular(612);

        layout.Modo.Should().Be(ModoDaBarra.Capsula);
        layout.Posicoes.Should().OnlyContain(p => p.Largura == 200);
        var ultima = layout.Posicoes[^1];
        (ultima.X + ultima.Largura).Should().Be(612);
    }

    [Fact]
    public void Exatamente_no_limite_ainda_e_capsula() => Calcular(312).Modo.Should().Be(ModoDaBarra.Capsula);

    [Fact]
    public void Um_pixel_a_menos_vira_so_icone() => Calcular(311).Modo.Should().Be(ModoDaBarra.SoIcone);

    [Fact]
    public void Sem_espaco_nem_para_os_icones_quebra_em_linhas()
    {
        var layout = Calcular(90);

        layout.Modo.Should().Be(ModoDaBarra.Linhas);
        layout.Posicoes.Select(p => p.Linha).Should().Equal(0, 0, 1);
        layout.Posicoes[2].Y.Should().Be(38);
        layout.Altura.Should().Be(70);
    }

    [Fact]
    public void Mais_estreita_que_uma_pilula_fica_uma_por_linha() =>
        Calcular(30).Posicoes.Select(p => p.Linha).Should().Equal(0, 1, 2);

    [Fact]
    public void Largura_infinita_usa_o_tamanho_natural()
    {
        var layout = Calcular(double.PositiveInfinity);

        layout.Modo.Should().Be(ModoDaBarra.Capsula);
        layout.Largura.Should().Be(312);
    }

    [Fact]
    public void Barra_vazia_nao_ocupa_altura() =>
        CalculoDaBarra.Calcular([], [], 300, 32, 6).Altura.Should().Be(0);

    [Fact]
    public void Com_nome_sem_espaco_quebra_em_linhas_mantendo_a_largura_com_texto()
    {
        var layout = CalculoDaBarra.Calcular(_completas, _compactas, 250, 32, 6, comNome: true);

        layout.Modo.Should().Be(ModoDaBarra.Linhas);
        layout.Posicoes.Should().OnlyContain(p => p.Largura == 100);
        layout.Posicoes.Select(p => p.Linha).Should().Equal(0, 0, 1);
        layout.Altura.Should().Be(70);
    }

    [Fact]
    public void Com_nome_cabendo_continua_capsula() =>
        CalculoDaBarra.Calcular(_completas, _compactas, 312, 32, 6, comNome: true).Modo.Should().Be(ModoDaBarra.Capsula);

    [Fact]
    public void Com_transbordo_fica_numa_linha_e_oculta_as_que_nao_cabem()
    {
        // Três pílulas de 100 e a Mais (60) por último: em 280 cabem duas e a Mais; a terceira vai para o menu.
        var layout = CalculoDaBarra.Calcular([100, 100, 100, 60], [40, 40, 40, 40], 280, 32, 6, comNome: true, transbordo: 3);

        layout.Modo.Should().Be(ModoDaBarra.Transbordo);
        layout.Altura.Should().Be(32);
        layout.Posicoes.Select(p => p.Oculta).Should().Equal(false, false, true, false);
        layout.Posicoes.Should().OnlyContain(p => p.Linha == 0);
        var mais = layout.Posicoes[3];
        (mais.X + mais.Largura).Should().BeApproximately(280, 0.001);
    }

    [Fact]
    public void Transbordo_corta_na_primeira_que_nao_cabe_sem_pular_para_uma_menor()
    {
        var layout = CalculoDaBarra.Calcular([100, 200, 50, 60], [40, 40, 40, 40], 230, 32, 6, comNome: true, transbordo: 3);

        layout.Posicoes.Select(p => p.Oculta).Should().Equal(false, true, true, false);
    }

    [Fact]
    public void Transbordo_mantem_a_pilula_mais_no_lugar_dela_na_ordem()
    {
        var layout = CalculoDaBarra.Calcular([60, 100, 100, 100], [40, 40, 40, 40], 280, 32, 6, comNome: true, transbordo: 0);

        layout.Posicoes.Select(p => p.Oculta).Should().Equal(false, false, false, true);
        layout.Posicoes[0].X.Should().Be(0);
    }

    [Fact]
    public void Sem_espaco_nem_para_a_mais_ela_continua_sozinha() =>
        CalculoDaBarra.Calcular([100, 60], [40, 40], 30, 32, 6, comNome: true, transbordo: 1)
            .Posicoes.Select(p => p.Oculta).Should().Equal(true, false);

    [Fact]
    public void Com_transbordo_cabendo_tudo_continua_capsula() =>
        CalculoDaBarra.Calcular([100, 100, 60], [40, 40, 40], 400, 32, 6, comNome: true, transbordo: 2).Modo.Should().Be(ModoDaBarra.Capsula);

    [Fact]
    public void Barra_flutuante_esconde_o_que_transborda_e_devolve_ao_sair_dela()
    {
        WpfDeTeste.ExecutarAsync(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var barra = new BarraDePilulas { SempreComNome = true };
            var pilulas = Enumerable.Range(0, 6).Select(i => new Pilula { Texto = $"Ação número {i}" }).ToList();
            var mais = new Pilula { Texto = "Mais" };
            pilulas.ForEach(p => barra.Children.Add(p));
            barra.Children.Add(mais);
            barra.PilulaDoTransbordo = mais;

            barra.Measure(new System.Windows.Size(300, double.PositiveInfinity));

            barra.Modo.Should().Be(ModoDaBarra.Transbordo);
            barra.DesiredSize.Height.Should().Be(mais.DesiredSize.Height);
            mais.Visibility.Should().Be(System.Windows.Visibility.Visible);
            barra.Transbordadas.Should().NotBeEmpty().And.OnlyContain(p => p.Visibility == System.Windows.Visibility.Hidden);
            barra.Transbordadas.Should().Equal(pilulas.Skip(pilulas.Count - barra.Transbordadas.Count));

            barra.SempreComNome = false;
            barra.Measure(new System.Windows.Size(300, double.PositiveInfinity));
            barra.Transbordadas.Should().BeEmpty();
            pilulas.Should().OnlyContain(p => p.Visibility == System.Windows.Visibility.Visible);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void Barra_sempre_com_nome_nao_reduz_as_pilulas_a_icone()
    {
        WpfDeTeste.ExecutarAsync(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var barra = new BarraDePilulas { SempreComNome = true };
            var pilulas = Enumerable.Range(0, 6).Select(i => new Pilula { Texto = $"Ação número {i}" }).ToList();
            pilulas.ForEach(p => barra.Children.Add(p));

            barra.Measure(new System.Windows.Size(200, double.PositiveInfinity));

            barra.Modo.Should().Be(ModoDaBarra.Linhas);
            pilulas.Should().OnlyContain(p => !p.Compacta);
            barra.SempreComNome = false;
            barra.Measure(new System.Windows.Size(200, double.PositiveInfinity));
            pilulas.Should().OnlyContain(p => p.Compacta);
            return Task.CompletedTask;
        });
    }
}
