using System.Windows.Media.Imaging;
using GitStation.App.Icones;

namespace GitStation.App.Tests;

public sealed class IconeDoLogoTests
{
    [Fact]
    public void Icone_padrao_e_o_ico_do_logo_com_todos_os_tamanhos_da_barra()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var icone = Assert.IsAssignableFrom<BitmapFrame>(ServicoDeIcones.IconePadrao());

            // O WPF escolhe o quadro pelo decodificador: sem ele, a barra de tarefas reduziria a imagem de 256 px.
            Assert.IsType<IconBitmapDecoder>(icone.Decoder);
            var larguras = icone.Decoder.Frames.Select(q => q.PixelWidth).ToHashSet();
            Assert.Superset(new HashSet<int> { 16, 20, 24, 32, 40, 48, 64, 256 }, larguras);
            Assert.Equal(256, icone.PixelWidth);
            Assert.Same(icone, ServicoDeIcones.IconePadrao());
        });
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void Na_barra_o_hexagono_ocupa_a_altura_toda_do_quadro(int tamanho)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var quadro = ((BitmapFrame)ServicoDeIcones.IconePadrao()).Decoder.Frames.First(q => q.PixelWidth == tamanho);
            var bgra = new FormatConvertedBitmap(quadro, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            var pixels = new byte[tamanho * tamanho * 4];
            bgra.CopyPixels(pixels, tamanho * 4, 0);
            var linhas = Enumerable.Range(0, tamanho).Where(y => Enumerable.Range(0, tamanho).Any(x => pixels[((y * tamanho) + x) * 4 + 3] > 40)).ToList();

            // Antes o logo vinha do quadro de 400 do SVG, com margem, e parecia menor que os ícones vizinhos na barra.
            (linhas[^1] - linhas[0] + 1).Should().BeGreaterThanOrEqualTo(tamanho - 1);
        });
    }
}
