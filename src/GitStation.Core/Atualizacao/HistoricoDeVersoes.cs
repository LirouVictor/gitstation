using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GitStation.Core.Atualizacao;

public sealed record SecaoDasNotas(string Titulo, IReadOnlyList<string> Itens);

public sealed record NotasDaVersao(string Versao, DateOnly? Data, IReadOnlyList<SecaoDasNotas> Secoes);

/// <summary>
/// Lê o formato do CHANGELOG.md (português) e do CHANGELOG.en.md incluídos no aplicativo, e das notas que acompanham
/// o pacote. As notas do pacote trazem as duas línguas: o trecho em inglês começa na linha <see cref="MarcaDoIngles"/>.
/// </summary>
public static partial class HistoricoDeVersoes
{
    /// <summary>Separa, nas notas do pacote, o trecho em português do trecho em inglês (o release.yml escreve assim).</summary>
    public const string MarcaDoIngles = "### English";

    static readonly Lazy<IReadOnlyList<NotasDaVersao>> _portugues = new(() => Carregar("GitStation.Changelog"));
    static readonly Lazy<IReadOnlyList<NotasDaVersao>> _ingles = new(() => Carregar("GitStation.Changelog.en"));
    static readonly Lazy<IReadOnlyList<NotasDaVersao>> _inglesComReserva = new(() => ComReserva(_ingles.Value, _portugues.Value));

    /// <summary>Histórico no idioma da interface; versão que faltar no inglês aparece em português.</summary>
    public static IReadOnlyList<NotasDaVersao> Incorporado => EmIngles ? _inglesComReserva.Value : _portugues.Value;

    static bool EmIngles => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    static IReadOnlyList<NotasDaVersao> Carregar(string nome)
    {
        using var recurso = typeof(HistoricoDeVersoes).Assembly.GetManifestResourceStream(nome);
        if (recurso is null) return [];
        using var leitor = new StreamReader(recurso);
        return Ler(leitor);
    }

    internal static IReadOnlyList<NotasDaVersao> ComReserva(IReadOnlyList<NotasDaVersao> traduzido, IReadOnlyList<NotasDaVersao> portugues)
    {
        var porVersao = traduzido.ToDictionary(v => v.Versao, StringComparer.Ordinal);
        return [.. portugues.Select(v => porVersao.GetValueOrDefault(v.Versao) ?? v),
            .. traduzido.Where(v => !portugues.Any(p => p.Versao == v.Versao))];
    }

    internal static IReadOnlyList<NotasDaVersao> Ler(TextReader leitor)
    {
        var versoes = new List<NotasDaVersao>();
        (string Versao, DateOnly Data)? cabecalho = null;
        var notas = new List<string>();
        while (leitor.ReadLine() is { } linha)
        {
            if (linha.StartsWith("## ", StringComparison.Ordinal))
            {
                Adicionar();
                cabecalho = LerCabecalho(linha);
                notas.Clear();
            }
            else if (cabecalho is not null) notas.Add(linha);
        }
        Adicionar();
        return versoes.AsReadOnly();

        void Adicionar()
        {
            if (cabecalho is { } v) versoes.Add(new(v.Versao, v.Data, LerSecoes(notas)));
        }
    }

    public static NotasDaVersao DoFeed(string versao, string? markdown) => DoFeed(versao, markdown, EmIngles);

    internal static NotasDaVersao DoFeed(string versao, string? markdown, bool emIngles)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return new(versao, null, []);
        var linhas = NoIdioma(markdown.Trim().Split('\n'), emIngles);
        if (LerCabecalho(linhas[0]) is { } v && v.Versao == versao)
            return new(versao, v.Data, LerSecoes(linhas.Skip(1)));

        return new(versao, null, LerSecoes(linhas));
    }

    // Sem a marca (notas antigas), vale o texto todo. Com ela, o cabeçalho "## X - data" do começo vale para as duas.
    static string[] NoIdioma(string[] linhas, bool emIngles)
    {
        var marca = Array.FindIndex(linhas, l => l.Trim() == MarcaDoIngles);
        if (marca < 0) return linhas;
        var ingles = linhas[(marca + 1)..];
        if (!emIngles || !ingles.Any(l => l.TrimStart().StartsWith("- ", StringComparison.Ordinal))) return linhas[..marca];
        return LerCabecalho(linhas[0]) is null ? ingles : [linhas[0], .. ingles];
    }

    static (string Versao, DateOnly Data)? LerCabecalho(string linha)
    {
        if (!linha.StartsWith("## ", StringComparison.Ordinal)) return null;
        var partes = linha[3..].Split(" - ", 2, StringSplitOptions.TrimEntries);
        if (partes.Length != 2 || !Version.TryParse(partes[0], out var versao) || versao.Build < 0 || versao.Revision >= 0
            || !DateOnly.TryParseExact(partes[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)) return null;
        return (partes[0], data);
    }

    static ReadOnlyCollection<SecaoDasNotas> LerSecoes(IEnumerable<string> linhas)
    {
        var secoes = new List<SecaoDasNotas>();
        var titulo = Mensagens.Ler("HistoricoNotasDaVersao");
        var itens = new List<string>();
        foreach (var texto in linhas)
        {
            var linha = texto.Trim();
            if (linha.Length == 0) continue;
            if (linha.StartsWith("### ", StringComparison.Ordinal))
            {
                Adicionar();
                titulo = SemNegrito(linha[4..]);
            }
            else itens.Add(SemNegrito(linha.StartsWith("- ", StringComparison.Ordinal) ? linha[2..] : linha));
        }
        Adicionar();
        return secoes.AsReadOnly();

        void Adicionar()
        {
            if (itens.Count == 0) return;
            secoes.Add(new(titulo, itens.AsReadOnly()));
            itens = [];
        }
    }

    static string SemNegrito(string texto) => NegritoEmMarkdown().Replace(texto,
        trecho => trecho.Groups["negrito"].Success ? trecho.Groups["negrito"].Value : trecho.Value);

    [GeneratedRegex(@"`[^`]*`|\*\*(?<negrito>[^*]+)\*\*")]
    private static partial Regex NegritoEmMarkdown();
}
