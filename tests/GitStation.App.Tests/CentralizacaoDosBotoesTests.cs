using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;
using Wpf.Ui.Controls;

namespace GitStation.App.Tests;

/// <summary>
/// Texto e ícone no centro das pílulas, fichas e botões (regra <c>Texto.Centrado</c>). Mede a tinta de verdade: desenha o
/// controle em vermelho sobre branco e compara o centro da caixa da tinta com o centro do controle.
/// </summary>
public sealed class CentralizacaoDosBotoesTests
{
    const double Tolerancia = 1.0;

    public static TheoryData<string> Pilulas => ["so-texto", "icone-e-texto", "compacta-acima", "compacta-abaixo", "texto-e-menu"];

    [Theory]
    [MemberData(nameof(Pilulas))]
    public void Pilula_tem_o_conteudo_no_centro(string caso)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var pilula = caso switch
            {
                "so-texto" => new Pilula { Texto = "Exibir" },
                "icone-e-texto" => new Pilula { Texto = "Exibir", Icone = SymbolRegular.Eye24 },
                "compacta-acima" => new Pilula { Texto = "Anterior", Icone = SymbolRegular.ChevronUp24, Compacta = true },
                "compacta-abaixo" => new Pilula { Texto = "Próxima", Icone = SymbolRegular.ChevronDown24, Compacta = true },
                _ => new Pilula { Texto = "Mais", Icone = SymbolRegular.MoreHorizontal24, Menu = new ContextMenu() },
            };
            pilula.Foreground = pilula.Cor = Brushes.Red;
            pilula.Background = pilula.BorderBrush = Brushes.White;
            Conferir(pilula, caso);
        });
    }

    [Fact]
    public void Ficha_do_diff_tem_o_texto_no_centro()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var estilo = new PainelMonaco().Ficha.Style;
            var ficha = new Border { Style = estilo, Background = Brushes.White, BorderBrush = Brushes.White };
            ficha.Child = new System.Windows.Controls.TextBlock { Text = "Mudanca 1 de 2", Foreground = Brushes.Red, FontWeight = FontWeights.SemiBold };
            Conferir(ficha, "ficha");
        });
    }

    // Botões com ContentPresenter (segmentos do histórico, botões da Saída): o estilo implícito centra o texto e não mexe no ícone.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Botao_com_estilo_implicito_centra_texto_e_icone(bool comIcone)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            const string modelo = """
                <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
                  <Border Background="White" Padding="10,0">
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center">
                      <ContentPresenter.Resources><Style TargetType="TextBlock" BasedOn="{StaticResource Texto.Centrado}"/></ContentPresenter.Resources>
                    </ContentPresenter>
                  </Border>
                </ControlTemplate>
                """;
            var botao = new System.Windows.Controls.Button
            {
                Template = (ControlTemplate)XamlReader.Parse(modelo),
                Height = 32,
                Foreground = Brushes.Red,
                Content = comIcone ? new SymbolIcon { Symbol = SymbolRegular.ChevronDown24, FontSize = 16, Foreground = Brushes.Red } : "Exibir",
            };
            Conferir(botao, comIcone ? "botao-icone" : "botao-texto");
        });
    }

    static void Conferir(FrameworkElement controle, string caso)
    {
        var (dx, dy) = Desvio(controle);
        dx.Should().BeInRange(-Tolerancia, Tolerancia, $"{caso}: conteúdo deslocado na horizontal");
        dy.Should().BeInRange(-Tolerancia, Tolerancia, $"{caso}: conteúdo deslocado na vertical");
    }

    /// <summary>Distância (px) do centro da tinta ao centro do controle, desenhado a 4x.</summary>
    static (double Dx, double Dy) Desvio(FrameworkElement controle)
    {
        var fundo = new Border { Background = Brushes.White, Child = controle };
        fundo.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        fundo.Arrange(new Rect(fundo.DesiredSize));
        fundo.UpdateLayout();
        const double escala = 4;
        var (l, a) = ((int)Math.Ceiling(fundo.ActualWidth * escala), (int)Math.Ceiling(fundo.ActualHeight * escala));
        var bmp = new RenderTargetBitmap(l, a, 96 * escala, 96 * escala, PixelFormats.Pbgra32);
        bmp.Render(fundo);
        var px = new byte[l * a * 4];
        bmp.CopyPixels(px, l * 4, 0);
        int x0 = l, x1 = -1, y0 = a, y1 = -1;
        for (var y = 0; y < a; y++)
            for (var x = 0; x < l; x++)
            {
                // Tinta: opaco e sem verde (vermelho sobre branco). A última coluna do bitmap pode sobrar transparente.
                var i = ((y * l) + x) * 4;
                if (px[i + 3] < 128 || px[i + 1] > 128) continue;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }

        x1.Should().BeGreaterThan(-1, "o controle desenhou alguma coisa");
        return (((x0 + x1 + 1) / 2.0 / escala) - (fundo.ActualWidth / 2), ((y0 + y1 + 1) / 2.0 / escala) - (fundo.ActualHeight / 2));
    }
}
