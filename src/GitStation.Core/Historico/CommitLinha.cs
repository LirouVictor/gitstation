using System.Text;

namespace GitStation.Core.Historico;

/// <param name="Origem">Branches onde o commit foi encontrado, em texto curto.</param>
public sealed record CommitResumido(string Hash, string Curto, string Data, string Autor, string Assunto, string Origem = "");

/// <summary>
/// Uma linha do histórico. <see cref="AutorTexto"/> fica pronto para o filtro de autor; <see cref="Texto"/> é montado na hora
/// (só o índice o lê, uma vez): guardá-lo custava ~300 bytes por commit, ~9 MB num histórico de 27 mil.
/// </summary>
public sealed record CommitLinha
{
    /// <param name="autorTexto">Autor e e-mail em minúsculas já prontos (o leitor reaproveita o mesmo texto entre commits do mesmo autor).</param>
    public CommitLinha(string hash, string autor, string email, string assunto, string refs, DateTime data, bool merge = false,
        IReadOnlyList<string>? pais = null, string? autorTexto = null)
    {
        Hash = hash;
        Autor = autor;
        Email = email;
        Assunto = assunto;
        Refs = refs;
        Data = data;
        Merge = merge;
        Pais = pais ?? [];
        AutorTexto = autorTexto ?? TextoDoAutor(autor, email);
    }

    internal static string TextoDoAutor(string autor, string email) => $"{autor} {email}".ToLowerInvariant();

    public string Hash { get; }

    public string Curto => Hash[..Math.Min(9, Hash.Length)];

    public string Autor { get; }

    public string Email { get; }

    public string Assunto { get; }

    public string Refs { get; }

    public DateTime Data { get; }

    public bool Merge { get; }

    public IReadOnlyList<string> Pais { get; }

    /// <summary>Hash, assunto, autor, e-mail e refs em minúsculas.</summary>
    public string Texto => $"{Hash} {Assunto} {Autor} {Email} {Refs}".ToLowerInvariant();

    /// <summary>Autor e e-mail em minúsculas.</summary>
    public string AutorTexto { get; }

    /// <summary>
    /// O mesmo que procurar em <see cref="Texto"/> sem montá-lo. O trecho (já em minúsculas) não tem espaço, então nunca atravessa
    /// dois campos.
    /// </summary>
    internal bool Contem(string trecho) => Ascii.IsValid(trecho)
        ? ContemCampo(Hash, trecho) || ContemCampo(Assunto, trecho) || ContemCampo(Autor, trecho)
            || ContemCampo(Email, trecho) || ContemCampo(Refs, trecho)
        : Texto.Contains(trecho, StringComparison.Ordinal);

    // Fora do ASCII, ignorar caixa pode divergir de procurar no texto convertido em minúsculas.
    static bool ContemCampo(string campo, string trecho) => Ascii.IsValid(campo)
        ? campo.Contains(trecho, StringComparison.OrdinalIgnoreCase)
        : campo.ToLowerInvariant().Contains(trecho, StringComparison.Ordinal);
}
