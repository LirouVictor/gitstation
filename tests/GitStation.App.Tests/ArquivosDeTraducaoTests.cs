using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GitStation.App.Tests;

/// <summary>Confere os arquivos de tradução (Textos do app e Mensagens do Core) lado a lado, idioma por idioma.</summary>
public sealed partial class ArquivosDeTraducaoTests
{
    public static TheoryData<string> Catalogos => new()
    {
        Path.Combine("src", "GitStation.App", "Localizacao", "Textos"),
        Path.Combine("src", "GitStation.Core", "Localizacao", "Mensagens"),
    };

    [Theory]
    [MemberData(nameof(Catalogos))]
    public void Cada_traducao_tem_as_mesmas_chaves_e_os_mesmos_marcadores_do_portugues(string catalogo)
    {
        var portugues = Ler(Path.Combine(Raiz(), catalogo + ".resx"));
        var traducoes = Directory.GetFiles(Path.GetDirectoryName(Path.Combine(Raiz(), catalogo))!, Path.GetFileName(catalogo) + ".*.resx");
        traducoes.Should().NotBeEmpty();

        foreach (var arquivo in traducoes)
        {
            var traducao = Ler(arquivo);
            traducao.Keys.Should().BeEquivalentTo(portugues.Keys, $"{Path.GetFileName(arquivo)} acompanha o português");
            foreach (var (chave, texto) in portugues)
            {
                traducao[chave].Should().NotBeNullOrWhiteSpace($"{chave} em {Path.GetFileName(arquivo)}");
                Marcadores(traducao[chave]).Should().BeEquivalentTo(Marcadores(texto), $"{chave} em {Path.GetFileName(arquivo)} usa os mesmos argumentos");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Catalogos))]
    public void Plural_tem_as_duas_formas_e_recebe_a_quantidade(string catalogo)
    {
        var portugues = Ler(Path.Combine(Raiz(), catalogo + ".resx"));
        foreach (var chave in portugues.Keys.Where(k => k.EndsWith("_Um", StringComparison.Ordinal) || k.EndsWith("_Outros", StringComparison.Ordinal)))
        {
            var raiz = chave[..chave.LastIndexOf('_')];
            portugues.Should().ContainKeys(raiz + "_Um", raiz + "_Outros");
            Marcadores(portugues[chave]).Should().Contain("{0}", $"{chave} mostra a quantidade");
        }
    }

    static Dictionary<string, string> Ler(string arquivo) =>
        XDocument.Load(arquivo).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "", StringComparer.Ordinal);

    static string[] Marcadores(string texto) =>
        [.. Marcador().Matches(texto).Select(m => "{" + m.Groups[1].Value + "}").Distinct().Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}")]
    private static partial Regex Marcador();

    internal static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "GitStation.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new DirectoryNotFoundException("GitStation.sln não encontrado acima da pasta dos testes.");
    }
}
