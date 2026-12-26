using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.CherryPick;

namespace GitStation.App.Tests;

/// <summary>
/// Complementa o <see cref="LiteraisEmPortuguesTests"/>: acha português sem acento ("Na fila", "Carregando…"). A palavra denuncia
/// quando aparece nos textos em português dos recursos e em nenhum texto em inglês.
/// </summary>
public sealed partial class PortuguesSemAcentoTests
{
    static readonly string Fontes = Path.Combine(ArquivosDeTraducaoTests.Raiz(), "src");

    static readonly HashSet<string> SoEmPortugues = LerVocabulario();

    [GeneratedRegex(@"\p{L}{3,}")]
    private static partial Regex Palavra();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comentario();

    // O valor de um Setter também pode ser id ou nome de cor: ali só conta com espaço.
    [GeneratedRegex(@"\b(?:(?:Text|Content|Header|ToolTip|Title|PlaceholderText|Message|AutomationProperties\.(?:Name|HelpText))=""(?<t>[^""{]+)""|Value=""(?<t>[^""{ ]+ [^""{]*)"")|>(?<t>[^<>{]+)<")]
    private static partial Regex TextoDoXaml();

    [GeneratedRegex(@"\b(Log(Information|Warning|Error|Debug|Trace|Critical)?|Registrar)\s*\(|new \w+Exception\(")]
    private static partial Regex LinhaSemTextoExibido();

    [Fact]
    public void Xaml_nao_tem_texto_em_portugues_fora_dos_recursos()
    {
        var achados = new List<string>();
        foreach (var arquivo in Arquivos("*.xaml"))
        {
            var texto = Comentario().Replace(File.ReadAllText(arquivo), m => new string('\n', m.Value.Count(c => c == '\n')));
            achados.AddRange(TextoDoXaml().Matches(texto).Where(m => EmPortugues(m.Groups["t"].Value))
                .Select(m => $"{Path.GetFileName(arquivo)}:{texto[..m.Index].Count(c => c == '\n') + 1}: {m.Groups["t"].Value.Trim()}"));
        }

        string.Join("\n", achados).Should().BeEmpty("texto exibido no XAML usa {loc:Texto Chave} (docs/TRADUCAO.md)");
    }

    /// <summary>Só frases (com espaço ou reticências): palavra solta costuma ser id, e essa continua dependendo da revisão.</summary>
    [Fact]
    public void Codigo_nao_tem_frase_em_portugues_fora_dos_recursos()
    {
        // Dados que o código compara ou grava, um trecho de log e uma expressão regular: nada disso é exibido.
        string[] excecoes =
        [
            "não é conhecido", "não foi possível resolver", "tempo limite", "Pull com stash", "clean {modo}", ", interrompida",
            @"Applied patch to '(?<caminho>[^']+)' (?<como>with conflicts|cleanly)\.",
        ];
        var achados = new List<string>();
        foreach (var arquivo in Arquivos("*.cs"))
        {
            var codigo = File.ReadAllText(arquivo);
            var linhas = codigo.Split('\n');
            achados.AddRange(LiteraisEmPortuguesTests.Literais(codigo)
                .Where(l => (l.Texto.Contains(' ') || l.Texto.Contains('…')) && EmPortugues(l.Texto) && !excecoes.Contains(l.Texto)
                    && !LinhaSemTextoExibido().IsMatch(linhas[l.Linha - 1]) && !linhas[l.Linha - 1].Contains("xmlns=", StringComparison.Ordinal))
                .Select(l => $"{Path.GetFileName(arquivo)}:{l.Linha}: {l.Texto}"));
        }

        string.Join("\n", achados).Should().BeEmpty("texto exibido vai para Textos.resx/Mensagens.resx (docs/TRADUCAO.md)");
    }

    [Theory]
    [InlineData("Na fila", true)]
    [InlineData("Carregando…", true)]
    [InlineData("Fetch, pull, commit", false)]
    public void O_vocabulario_reconhece_portugues_sem_acento(string texto, bool esperado) => EmPortugues(texto).Should().Be(esperado);

    [Fact]
    public void Itens_da_fila_e_linhas_do_historico_seguem_o_idioma()
    {
        TextosEmInglesNasTelasTests.NoIdioma("en", () => Enum.GetValues<EstadoDoItem>()
            .Select(e => new PassoDaFila(new ItemDaFila { Estado = e }).Situacao).ToArray())
            .Should().BeEquivalentTo("Pending", "Applying", "Applied", "Skipped", "Conflict", "Error", "Undone");
        TextosEmInglesNasTelasTests.NoIdioma("pt-BR", () => new PassoDaFila(new ItemDaFila { Estado = EstadoDoItem.Pulado }).Situacao).Should().Be("Pulado");
        TextosEmInglesNasTelasTests.NoIdioma("en", () => GitStation.Core.Localizacao.Mensagens.Ler("EstadoLimpo")).Should().Be("clean");
    }

    static bool EmPortugues(string texto) => Palavra().Matches(texto).Any(p => SoEmPortugues.Contains(p.Value));

    static IEnumerable<string> Arquivos(string filtro) =>
        new[] { "GitStation.App", "GitStation.Core" }.Select(p => Path.Combine(Fontes, p))
            .SelectMany(p => Directory.EnumerateFiles(p, filtro, SearchOption.AllDirectories).Where(a => !LiteraisEmPortuguesTests.Ignorado(p, a)));

    static HashSet<string> LerVocabulario()
    {
        HashSet<string> Palavras(string sufixo) => new[] { "GitStation.App/Localizacao/Textos", "GitStation.Core/Localizacao/Mensagens" }
            .SelectMany(b => XDocument.Load(Path.Combine(Fontes, b + sufixo)).Root!.Elements("data"))
            .SelectMany(d => Palavra().Matches((string?)d.Element("value") ?? "").Select(p => p.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var portugues = Palavras(".resx");
        portugues.ExceptWith(Palavras(".en.resx"));
        return portugues;
    }
}
