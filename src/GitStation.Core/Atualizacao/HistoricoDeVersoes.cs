using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GitStation.Core.Atualizacao;

public sealed record SecaoDasNotas(string Titulo, IReadOnlyList<string> Itens);

public sealed record NotasDaVersao(string Versao, DateOnly? Data, IReadOnlyList<SecaoDasNotas> Secoes);

/// <summary>Lê o formato do CHANGELOG.md incluído no aplicativo e das notas que acompanham o pacote.</summary>
public static partial class HistoricoDeVersoes
{
    static readonly Lazy<IReadOnlyList<NotasDaVersao>> _incorporado = new(Carregar);

    public static IReadOnlyList<NotasDaVersao> Incorporado => _incorporado.Value;

    static IReadOnlyList<NotasDaVersao> Carregar()
    {
        using var recurso = typeof(HistoricoDeVersoes).Assembly.GetManifestResourceStream("GitStation.Changelog");
        if (recurso is null) return [];
        using var leitor = new StreamReader(recurso);
        return Ler(leitor);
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

    public static NotasDaVersao DoFeed(string versao, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return new(versao, null, []);
        var linhas = markdown.Trim().Split('\n');
        if (LerCabecalho(linhas[0]) is { } v && v.Versao == versao)
            return new(versao, v.Data, LerSecoes(linhas.Skip(1)));

        return new(versao, null, LerSecoes(linhas));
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
