using System.IO;
using System.Xml.Linq;

namespace GitStation.App.Tests;

/// <summary>O título da barra (16 px, ver JanelaBase.xaml) começa na mesma coluna que o conteúdo de cada janela.</summary>
public sealed class AlinhamentoDoTituloTests
{
    const double RecuoDoTitulo = 16;

    [Fact]
    public void Conteudo_de_toda_janela_com_titulo_comeca_na_coluna_do_titulo()
    {
        var app = Path.Combine(Raiz(), "src", "GitStation.App");
        var separador = Path.DirectorySeparatorChar;
        var desalinhadas =
            from arquivo in Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            where !arquivo.Contains($"{separador}obj{separador}", StringComparison.Ordinal)
                  && !arquivo.Contains($"{separador}bin{separador}", StringComparison.Ordinal)
                  && !arquivo.Contains($"{separador}Galeria{separador}", StringComparison.Ordinal)
            let raiz = XDocument.Load(arquivo).Root!
            // Com título integrado a barra não mostra título: o conteúdo sobe até o topo.
            where raiz.Name.LocalName == "JanelaBase" && (string?)raiz.Attribute("TituloIntegrado") != "True"
            let conteudo = raiz.Elements().First(e => !e.Name.LocalName.Contains('.', StringComparison.Ordinal))
            let esquerda = Esquerda((string?)conteudo.Attribute("Margin"))
            where esquerda != RecuoDoTitulo
            select $"{Path.GetFileName(arquivo)}: {esquerda}";
        desalinhadas.Should().BeEmpty();
    }

    [Fact]
    public void Barra_da_janela_base_recua_o_titulo_so_pela_esquerda()
    {
        var arquivo = Path.Combine(Raiz(), "src", "GitStation.App", "Controles", "JanelaBase.xaml");
        var barra = XDocument.Load(arquivo).Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "PART_Barra");
        ((string?)barra.Attribute("Padding")).Should().Be("16,4,0,4", "o WPF UI soma a esquerda e a direita do Padding antes do título");
    }

    static double Esquerda(string? margem) =>
        margem is null ? 0 : double.Parse(margem.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture);

    static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new DirectoryNotFoundException("GitStation.sln não encontrado acima da pasta dos testes.");
    }
}
