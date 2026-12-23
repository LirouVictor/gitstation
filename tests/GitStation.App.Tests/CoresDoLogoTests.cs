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
/// O logo tem as mesmas cores em todo lugar (SVG, PNG, ICO, instalador, logo do app nos dois temas e faixa do topo): o azul
/// claro do tema escuro (#4D8DFF, lateral do S #3F7BE6) e o roxo claro (#A57AF0). O azul forte (#0046AF, lateral #0748A8) e o
/// roxo forte (#733BB5) de antes deixavam o ícone da barra de tarefas num tom diferente do logo dentro do app.
/// </summary>
public sealed partial class CoresDoLogoTests
{
    static readonly Color Azul = Color.FromRgb(0x4D, 0x8D, 0xFF);
    static readonly Color AzulDaLateral = Color.FromRgb(0x3F, 0x7B, 0xE6);
    static readonly Color Roxo = Color.FromRgb(0xA5, 0x7A, 0xF0);
    static readonly Color RoxoForte = Color.FromRgb(0x73, 0x3B, 0xB5);

    [Fact]
    public void Marca_e_faixa_acompanham_a_troca_de_tema()
    {
        WpfDeTeste.Executar(() =>
        {
            var painel = new StackPanel();
            var logo = new LogoGitStation();
            var faixa = new FaixaDoLogo();
            painel.Children.Add(logo);
            painel.Children.Add(faixa);
            painel.Resources.MergedDictionaries.Add(Tema.DicionarioDoTema.Montar(new Tema.CatalogoDeTemas().Buscar("mono-claro")!));
            var partes = ((Canvas)((Border)logo.Child).Child).Children.OfType<System.Windows.Shapes.Shape>()
                .Concat(faixa.Children.OfType<System.Windows.Shapes.Shape>()).ToList();
            var originais = partes.Select(p => p.Fill).ToList();
            LogoGitStation.SetMonocromatico(painel, true);
            foreach (var parte in partes)
            {
                var cor = ((SolidColorBrush)parte.Fill).Color;
                Math.Abs(cor.R - cor.B).Should().BeLessThan(10);
            }
            LogoGitStation.SetMonocromatico(painel, false);
            partes.Select(p => p.Fill).Should().Equal(originais);
        });
    }

    [Theory]
    [InlineData(Tema.CatalogoDeTemas.IdCafeEscuro)]
    [InlineData(Tema.CatalogoDeTemas.IdCafeClaro)]
    public void Cafe_troca_as_cores_do_logo_e_da_faixa_e_volta_as_originais(string id)
    {
        WpfDeTeste.Executar(() =>
        {
            var tema = new Tema.CatalogoDeTemas().Buscar(id)!;
            var painel = new StackPanel();
            var logo = new LogoGitStation();
            var faixa = new FaixaDoLogo();
            painel.Children.Add(logo);
            painel.Children.Add(faixa);
            painel.Resources.MergedDictionaries.Add(Tema.DicionarioDoTema.Montar(tema));
            painel.Resources["Tema.LogoCafe"].Should().Be(true);
            var partes = ((Canvas)((Border)logo.Child).Child).Children.OfType<System.Windows.Shapes.Shape>().ToList();
            var listras = faixa.Children.OfType<System.Windows.Shapes.Shape>().ToList();
            var originais = partes.Concat(listras).Select(p => p.Fill).ToList();

            LogoGitStation.SetCafe(painel, true);
            partes.Concat(listras).Select(p => p.Fill).Should().NotIntersectWith(originais);
            ((SolidColorBrush)partes[^2].Fill).Color.Should().Be(tema[Tema.PapelDeCor.Texto], "o S segue o texto do tema");
            listras.Select(p => ((SolidColorBrush)p.Fill).Color).Should().OnlyHaveUniqueItems();

            LogoGitStation.SetCafe(painel, false);
            partes.Concat(listras).Select(p => p.Fill).Should().Equal(originais);
        });
    }

    [Fact]
    public void Demais_temas_mantem_as_cores_do_logo() => WpfDeTeste.Executar(() =>
    {
        foreach (var tema in new Tema.CatalogoDeTemas().Todos.Where(t => !t.Id.StartsWith("cafe-", StringComparison.Ordinal)))
            Tema.DicionarioDoTema.Montar(tema)["Tema.LogoCafe"].Should().Be(false, tema.Id);
    });

    [Fact]
    public void Logo_e_station_do_app_usam_o_azul_e_o_roxo_claros_fora_do_monocromatico()
    {
        WpfDeTeste.Executar(() =>
        {
            var partes = ((Canvas)((Border)new LogoGitStation().Child).Child).Children.OfType<System.Windows.Shapes.Path>().ToList();
            ((SolidColorBrush)partes[^2].Fill).Color.Should().Be(Azul, "o S");
            ((SolidColorBrush)partes[^1].Fill).Color.Should().Be(AzulDaLateral, "a lateral do S");
            ((SolidColorBrush)partes[2].Fill).Color.Should().Be(Roxo, "o lado direito do hexágono");
            partes.Should().OnlyContain(p => p.Fill.IsFrozen, "as cores originais usam pincéis congelados");

            var station = LogoGitStation.Nome(16).Inlines.OfType<Run>().Single(r => r.Text == "Station");
            ((SolidColorBrush)station.Foreground).Color.Should().Be(Azul);
        });
    }

    [Fact]
    public void Faixa_do_topo_usa_o_azul_e_o_roxo_claros()
    {
        WpfDeTeste.Executar(() =>
        {
            var cores = new FaixaDoLogo().Children.OfType<System.Windows.Shapes.Rectangle>().Select(r => ((SolidColorBrush)r.Fill).Color).ToList();
            cores.Should().HaveCount(5).And.Contain(Azul).And.Contain(Roxo)
                .And.NotContain(Color.FromRgb(0x00, 0x46, 0xAF)).And.NotContain(RoxoForte);
        });
    }

    [Fact]
    public void Svg_tem_o_azul_e_o_roxo_claros_e_e_um_so_para_os_dois_temas()
    {
        var pasta = Path.Combine(Raiz(), "docs", "logo");
        var logo = File.ReadAllText(Path.Combine(pasta, "logo_desktop.svg"));

        Caminhos(logo).Should().HaveCount(6);
        logo.Should().Contain("#4D8DFF").And.Contain("#3F7BE6").And.Contain("#A57AF0")
            .And.NotContain("#0046AF").And.NotContain("#0748A8").And.NotContain("#733BB5");
        File.Exists(Path.Combine(pasta, "logo_desktop_escuro.svg")).Should().BeFalse("com o roxo claro, o logo do tema escuro é o mesmo");
        logo.Should().NotContain("<metadata").And.NotContain("c2pa", "o manifesto C2PA era 90% do arquivo e não faz parte do desenho");
    }

    [Fact]
    public void Readme_mostra_o_logo_pelo_png_e_nao_pelo_svg()
    {
        // No repositório privado o GitHub mostrava só o texto alternativo do SVG; os PNG aparecem normalmente.
        var readme = File.ReadAllText(Path.Combine(Raiz(), "README.md"));
        readme.Should().Contain("<img src=\"docs/logo/logo_readme.png\" alt=\"GitStation logo\"").And.NotContain("logo_desktop.svg");

        var png = BitmapDecoder.Create(new Uri(Path.Combine(Raiz(), "docs", "logo", "logo_readme.png")), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        png.PixelWidth.Should().Be(256);
        png.PixelHeight.Should().Be(256);
        var bgra = new FormatConvertedBitmap(png, PixelFormats.Bgra32, null, 0);
        var px = new byte[256 * 256 * 4];
        bgra.CopyPixels(px, 256 * 4, 0);
        px[3].Should().Be(0, "o canto do PNG é transparente");
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(48)]
    [InlineData(256)]
    public void Ico_tem_o_azul_e_o_roxo_claros_e_nao_os_fortes(int tamanho)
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

            opacos.Should().Contain(Azul).And.Contain(Roxo);
            opacos.Should().NotContain(c => c.R < 0x10 && c.G < 0x50 && c.B > 0x98, "nenhum pixel no azul forte de antes");
            opacos.Should().NotContain(RoxoForte);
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
