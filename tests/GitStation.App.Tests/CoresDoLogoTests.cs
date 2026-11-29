using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GitStation.App.Controles;
using GitStation.App.Icones;

namespace GitStation.App.Tests;

/// <summary>
/// O azul do logo é o azul claro do tema escuro (#4D8DFF, lateral do S #3F7BE6) em todo lugar: SVG, PNG, ICO, instalador,
/// logo e "Station" do app nos dois temas e a faixa do topo das janelas. O azul forte de antes (#0046AF, lateral #0748A8)
/// sumia no fundo escuro e na barra de tarefas. A variante <c>logo_desktop_escuro.svg</c> só troca o roxo.
/// </summary>
public sealed partial class CoresDoLogoTests
{
    static readonly Color Azul = Color.FromRgb(0x4D, 0x8D, 0xFF);
    static readonly Color AzulDaLateral = Color.FromRgb(0x3F, 0x7B, 0xE6);

    [Fact]
    public void Logo_e_station_do_app_usam_o_azul_claro_fixo_em_qualquer_tema()
    {
        WpfDeTeste.Executar(() =>
        {
            var partes = ((Canvas)((Border)new LogoGitStation().Child).Child).Children.OfType<System.Windows.Shapes.Path>().ToList();
            ((SolidColorBrush)partes[^2].Fill).Color.Should().Be(Azul, "o S");
            ((SolidColorBrush)partes[^1].Fill).Color.Should().Be(AzulDaLateral, "a lateral do S");

            var station = LogoGitStation.Nome(16).Inlines.OfType<Run>().Single(r => r.Text == "Station");
            ((SolidColorBrush)station.Foreground).Color.Should().Be(Azul);
        });
    }

    [Fact]
    public void Faixa_do_topo_usa_o_azul_claro_no_lugar_do_azul_forte()
    {
        WpfDeTeste.Executar(() =>
        {
            var cores = new FaixaDoLogo().Children.OfType<System.Windows.Shapes.Rectangle>().Select(r => ((SolidColorBrush)r.Fill).Color).ToList();
            cores.Should().HaveCount(5).And.Contain(Azul).And.NotContain(Color.FromRgb(0x00, 0x46, 0xAF));
        });
    }

    [Fact]
    public void Svgs_tem_o_mesmo_desenho_e_o_azul_claro_e_o_do_escuro_so_troca_o_roxo()
    {
        var pasta = Path.Combine(Raiz(), "docs", "logo");
        var logo = File.ReadAllText(Path.Combine(pasta, "logo_desktop.svg"));
        var escuro = File.ReadAllText(Path.Combine(pasta, "logo_desktop_escuro.svg"));

        Caminhos(escuro).Should().Equal(Caminhos(logo), "só as cores mudam");
        foreach (var svg in new[] { logo, escuro })
            svg.Should().Contain("#4D8DFF").And.Contain("#3F7BE6").And.NotContain("#0046AF").And.NotContain("#0748A8");
        logo.Should().Contain("#733BB5");
        escuro.Should().Contain("#A57AF0").And.NotContain("#733BB5");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(48)]
    [InlineData(256)]
    public void Ico_tem_o_azul_claro_e_nao_o_azul_forte(int tamanho)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var quadro = ((BitmapFrame)ServicoDeIcones.IconePadrao()).Decoder.Frames.First(q => q.PixelWidth == tamanho);
            var bgra = new FormatConvertedBitmap(quadro, PixelFormats.Bgra32, null, 0);
            var px = new byte[tamanho * tamanho * 4];
            bgra.CopyPixels(px, tamanho * 4, 0);
            var opacos = Enumerable.Range(0, tamanho * tamanho).Where(i => px[(i * 4) + 3] == 255)
                .Select(i => Color.FromRgb(px[(i * 4) + 2], px[(i * 4) + 1], px[i * 4])).ToList();

            opacos.Should().Contain(Azul);
            opacos.Should().NotContain(c => c.R < 0x10 && c.G < 0x50 && c.B > 0x98, "nenhum pixel no azul forte de antes");
        });
    }

    static string[] Caminhos(string svg) => [.. Desenho().Matches(svg).Select(m => m.Groups[1].Value)];

    [GeneratedRegex("<path fill=\"#[0-9A-F]{6}\" d=\"([^\"]+)\"")]
    private static partial Regex Desenho();

    static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new DirectoryNotFoundException("GitStation.sln não encontrado acima da pasta dos testes.");
    }
}
