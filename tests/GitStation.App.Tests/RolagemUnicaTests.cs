using System.IO;
using System.Xml.Linq;

namespace GitStation.App.Tests;

/// <summary>Uma rolagem só por área: lista, grade ou outra rolagem vertical dentro de uma página que já rola dá duas barras, uma dentro da outra.</summary>
public sealed class RolagemUnicaTests
{
    static readonly HashSet<string> ComRolagemPropria = ["ListBox", "ListView", "DataGrid", "GradePadrao", "ScrollViewer"];

    [Fact]
    public void Nenhuma_tela_poe_lista_ou_rolagem_vertical_dentro_de_outra_rolagem_vertical()
    {
        var app = Path.Combine(Raiz(), "src", "GitStation.App");
        var separador = Path.DirectorySeparatorChar;
        var aninhadas =
            from arquivo in Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            // A galeria é o catálogo de componentes para desenvolvimento, não uma tela do app.
            where !arquivo.Contains($"{separador}obj{separador}", StringComparison.Ordinal)
                  && !arquivo.Contains($"{separador}bin{separador}", StringComparison.Ordinal)
                  && !arquivo.Contains($"{separador}Galeria{separador}", StringComparison.Ordinal)
            from externa in XDocument.Load(arquivo).Descendants().Where(e => e.Name.LocalName == "ScrollViewer" && RolaNaVertical(e))
            from interna in externa.Descendants().Where(RolaNaVertical)
            select $"{Path.GetFileName(arquivo)}: {interna.Name.LocalName} {Nome(interna)}";
        aninhadas.Should().BeEmpty();
    }

    static bool RolaNaVertical(XElement elemento) =>
        ComRolagemPropria.Contains(elemento.Name.LocalName)
        && (string?)elemento.Attribute(elemento.Name.LocalName == "ScrollViewer" ? "VerticalScrollBarVisibility" : "ScrollViewer.VerticalScrollBarVisibility") != "Disabled";

    static string Nome(XElement elemento) =>
        (string?)elemento.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? "";

    static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new DirectoryNotFoundException("GitStation.sln não encontrado acima da pasta dos testes.");
    }
}
