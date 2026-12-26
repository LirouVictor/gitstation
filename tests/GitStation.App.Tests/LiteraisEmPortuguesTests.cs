using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GitStation.App.Tests;

/// <summary>
/// Texto exibido mora em Textos.resx (App) ou Mensagens.resx (Core). Este teste varre os .cs e acusa literal com acento,
/// o sinal mais barato de português esquecido no código. Frase sem acento escapa: o teste é rede, não garantia.
/// </summary>
public sealed partial class LiteraisEmPortuguesTests
{
    /// <summary>Pastas e arquivos fora da interface traduzida: galerias e roteiros de captura são ferramentas de desenvolvimento.</summary>
    static readonly string[] PastasIgnoradas = ["Galeria", "Localizacao", "bin", "obj"];

    static readonly string[] PrefixosIgnorados = ["Galeria", "Roteiro", "Verificacao", "DemoDiff"];

    /// <summary>Linhas que não chegam ao usuário: log, exceção de programação (bug, não mensagem) e Debug.</summary>
    [GeneratedRegex(@"\b(Log(Information|Warning|Error|Debug|Trace|Critical)?|Registrar|Debug\.|Trace\.)\b\s*\(|throw new (InvalidOperation|Argument|ArgumentOutOfRange|NotSupported|DirectoryNotFound)Exception")]
    private static partial Regex LinhaSemTextoExibido();

    /// <summary>Exceções justificadas: o texto não é da interface, é dado que o código compara.</summary>
    static readonly (string Arquivo, string Trecho, string Motivo)[] Excecoes =
    [
        ("FalhasDoGit.cs", "não é conhecido", "trecho da saída do git em português, comparado para reconhecer falha de rede"),
        ("FalhasDoGit.cs", "não foi possível resolver", "idem"),
        ("TemasDoEditor.cs", "Catppuccin Frappé", "nome próprio do tema"),
    ];

    [GeneratedRegex(@"[À-ÖØ-öø-ÿ]")]
    private static partial Regex Acento();

    [Fact]
    public void Codigo_do_app_e_do_core_nao_tem_texto_acentuado_fora_dos_recursos()
    {
        var achados = new List<string>();
        var usadas = new HashSet<(string, string, string)>();
        foreach (var projeto in new[] { "GitStation.App", "GitStation.Core" })
        {
            var pasta = Path.Combine(ArquivosDeTraducaoTests.Raiz(), "src", projeto);
            foreach (var arquivo in Directory.EnumerateFiles(pasta, "*.cs", SearchOption.AllDirectories).Where(a => !Ignorado(pasta, a)))
            {
                var texto = File.ReadAllText(arquivo);
                var linhas = texto.Split('\n');
                foreach (var (linha, literal) in Literais(texto))
                {
                    if (!Acento().IsMatch(literal) || LinhaSemTextoExibido().IsMatch(linhas[linha - 1])) continue;
                    var nome = Path.GetFileName(arquivo);
                    var excecao = Excecoes.FirstOrDefault(e => e.Arquivo == nome && literal.Contains(e.Trecho, StringComparison.Ordinal));
                    if (excecao.Arquivo is not null) { usadas.Add(excecao); continue; }
                    achados.Add($"{Path.GetRelativePath(pasta, arquivo)}:{linha}: \"{literal}\"");
                }
            }
        }

        achados.Should().BeEmpty("texto exibido vai para Textos.resx/Mensagens.resx (docs/TRADUCAO.md)");
        Excecoes.Except(usadas).Should().BeEmpty("exceção que não acha mais o literal sai da lista");
    }

    [Fact]
    public void Xaml_do_app_nao_tem_atributo_acentuado_fora_dos_recursos()
    {
        var pasta = Path.Combine(ArquivosDeTraducaoTests.Raiz(), "src", "GitStation.App");
        var achados = new List<string>();
        foreach (var arquivo in Directory.EnumerateFiles(pasta, "*.xaml", SearchOption.AllDirectories).Where(a => !Ignorado(pasta, a)))
        {
            var texto = ComentarioXaml().Replace(File.ReadAllText(arquivo), m => new string('\n', m.Value.Count(c => c == '\n')));
            foreach (Match atributo in AtributoXaml().Matches(texto))
                if (Acento().IsMatch(atributo.Groups[1].Value))
                    achados.Add($"{Path.GetRelativePath(pasta, arquivo)}:{texto[..atributo.Index].Count(c => c == '\n') + 1}: {atributo.Value}");
        }

        achados.Should().BeEmpty("texto exibido no XAML usa {loc:Texto Chave} (docs/TRADUCAO.md)");
    }

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex ComentarioXaml();

    [GeneratedRegex(@"[\w.:]+=""([^""{]*)""")]
    private static partial Regex AtributoXaml();

    [Fact]
    public void O_leitor_de_literais_ignora_comentarios_e_separa_a_interpolacao()
    {
        const string codigo = "var a = \"um\"; // \"comentário\"\n/* \"bloco\" */ var b = $\"x {F(\"dentro\")} y\";\nvar c = '\"'; var d = @\"v\"\"w\";";
        Literais(codigo).Select(l => l.Texto).Should().Equal("um", "x ", "dentro", " y", "v\"w");
    }

    internal static bool Ignorado(string raiz, string arquivo)
    {
        var partes = Path.GetRelativePath(raiz, arquivo).Split(Path.DirectorySeparatorChar);
        return partes[..^1].Any(p => PastasIgnoradas.Contains(p, StringComparer.Ordinal))
            || PrefixosIgnorados.Any(p => partes[^1].StartsWith(p, StringComparison.Ordinal));
    }

    /// <summary>Os pedaços de texto dos literais de string do arquivo, com a linha onde cada um começa. Comentários ficam de fora.</summary>
    internal static List<(int Linha, string Texto)> Literais(string codigo)
    {
        var achados = new List<(int, string)>();
        var i = 0;
        var linha = 1;
        Codigo(codigo, ref i, ref linha, achados, fecharEmChave: false);
        return achados;
    }

    static void Codigo(string s, ref int i, ref int linha, List<(int, string)> achados, bool fecharEmChave)
    {
        var profundidade = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '\n') { linha++; i++; }
            else if (c == '/' && Proximo(s, i) == '/') { while (i < s.Length && s[i] != '\n') i++; }
            else if (c == '/' && Proximo(s, i) == '*')
            {
                var fim = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                fim = fim < 0 ? s.Length : fim + 2;
                linha += s.AsSpan(i, fim - i).Count('\n');
                i = fim;
            }
            else if (c == '\'') PularCaractere(s, ref i);
            else if (c == '"' || ((c is '$' or '@') && Inicio(s, i) is > 0))
                Texto(s, ref i, ref linha, achados);
            else if (fecharEmChave && c == '{') { profundidade++; i++; }
            else if (fecharEmChave && c == '}' && profundidade-- == 0) { i++; return; }
            else i++;
        }
    }

    /// <summary>Quantos caracteres de prefixo ($, @, $@, @$, $$...) antecedem a aspa; 0 quando não é string.</summary>
    static int Inicio(string s, int i)
    {
        var j = i;
        while (j < s.Length && s[j] is '$' or '@') j++;
        return j < s.Length && s[j] == '"' && j > i ? j - i : 0;
    }

    static void Texto(string s, ref int i, ref int linha, List<(int, string)> achados)
    {
        var prefixo = Inicio(s, i);
        var interpolado = s.AsSpan(i, prefixo).Contains('$');
        var literal = s.AsSpan(i, prefixo).Contains('@');
        i += prefixo;
        var bruto = s.AsSpan(i).StartsWith("\"\"\"");
        var aspas = bruto ? s.AsSpan(i).IndexOfAnyExcept('"') is var n && n > 0 ? n : s.Length - i : 1;
        i += aspas;
        var atual = new StringBuilder();
        var inicio = linha;
        void Fechar(List<(int, string)> lista)
        {
            if (atual.Length > 0) lista.Add((inicio, atual.ToString()));
            atual.Clear();
        }

        while (i < s.Length)
        {
            var c = s[i];
            if (bruto && s.AsSpan(i).StartsWith(new string('"', aspas))) { i += aspas; break; }
            if (!bruto && c == '"' && literal && Proximo(s, i) == '"') { atual.Append('"'); i += 2; continue; }
            if (!bruto && c == '"') { i++; break; }
            if (!bruto && !literal && c == '\\') { atual.Append(Proximo(s, i) == 'n' ? '\n' : Proximo(s, i)); i += 2; continue; }
            if (!bruto && !literal && c == '\n') break; // string comum não atravessa linha: o leitor se perdeu, recomeça
            if (interpolado && c == '{' && Proximo(s, i) == '{') { atual.Append('{'); i += 2; continue; }
            if (interpolado && c == '}' && Proximo(s, i) == '}') { atual.Append('}'); i += 2; continue; }
            if (interpolado && c == '{')
            {
                Fechar(achados);
                i++;
                Codigo(s, ref i, ref linha, achados, fecharEmChave: true);
                inicio = linha;
                continue;
            }
            if (c == '\n') linha++;
            atual.Append(c);
            i++;
        }
        Fechar(achados);
    }

    static void PularCaractere(string s, ref int i)
    {
        i++;
        if (i < s.Length && s[i] == '\\') i++;
        var fim = s.IndexOf('\'', i + 1);
        i = fim < 0 || fim - i > 8 ? i : fim + 1;
    }

    static char Proximo(string s, int i) => i + 1 < s.Length ? s[i + 1] : '\0';
}
