using System.Text;
using System.Text.RegularExpressions;

namespace GitStation.Core.Operacoes.Patch;

/// <summary>Autor e mensagem de um patch gerado por <c>git format-patch</c> (o primeiro, se houver vários).</summary>
public sealed record CommitDoPatch(string Autor, string Assunto, int Quantidade);

/// <summary>
/// Leitura do texto de um patch, sem git: reconhecer, separar por arquivo e ler o que o git devolve. Os bytes passam por
/// Latin-1, que leva cada byte a um caractere e volta igual: CRLF, codificação e linhas binárias chegam intactas ao git.
/// </summary>
public static partial class TextoDoPatch
{
    static readonly Encoding Bytes = Encoding.Latin1;

    /// <summary>Começa com <c>diff --git</c> ou com a linha <c>From &lt;hash&gt;</c> do format-patch (espaços antes não contam).</summary>
    public static bool PareceUmPatch(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var inicio = texto.TrimStart();
        return inicio.StartsWith("diff --git ", StringComparison.Ordinal) || LinhaFrom().IsMatch(inicio);
    }

    /// <summary>
    /// Bytes do patch copiado como texto. Se até as linhas de cabeçalho (<c>diff --git</c>) chegaram com CRLF, quem copiou trocou
    /// todo LF por CRLF: um CRLF a menos volta ao original (o conteúdo que já era CRLF tinha virado CR CR LF).
    /// </summary>
    public static byte[] DoTextoCopiado(string texto)
    {
        if (CabecalhoComCrLf().IsMatch(texto)) texto = texto.Replace("\r\n", "\n", StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes(texto);
    }

    /// <summary>Autor e assunto do format-patch; nulo se não for um (sem a linha <c>From &lt;hash&gt;</c> e o cabeçalho de e-mail).</summary>
    public static CommitDoPatch? LerCommit(byte[] patch)
    {
        var linhas = Bytes.GetString(patch).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var primeira = Array.FindIndex(linhas, l => l.Length > 0);
        if (primeira < 0 || !LinhaFrom().IsMatch(linhas[primeira])) return null;
        string? autor = null, assunto = null;
        for (var i = primeira + 1; i < linhas.Length && linhas[i].Length > 0; i++)
        {
            if (linhas[i].StartsWith("From: ", StringComparison.Ordinal)) autor = Decodificar(Continuacao(linhas, i, "From: "));
            else if (linhas[i].StartsWith("Subject: ", StringComparison.Ordinal)) assunto = Decodificar(Continuacao(linhas, i, "Subject: "));
        }
        if (autor is null || assunto is null) return null;
        return new(autor, Prefixo().Replace(assunto, ""), linhas.Count(l => LinhaFrom().IsMatch(l)));
    }

    // Cabeçalho de e-mail dobrado: as linhas seguintes que começam com espaço continuam o mesmo campo.
    static string Continuacao(string[] linhas, int i, string campo)
    {
        var texto = new StringBuilder(linhas[i][campo.Length..]);
        while (i + 1 < linhas.Length && linhas[i + 1].Length > 0 && linhas[i + 1][0] is ' ' or '\t') texto.Append(' ').Append(linhas[++i].Trim());
        return texto.ToString().Trim();
    }

    // O format-patch grava nome e assunto com acento como "=?UTF-8?q?Jo=C3=A3o?=". Os bytes vieram por Latin-1.
    static string Decodificar(string texto)
    {
        var utf8 = EntrePalavras().Replace(Encoding.UTF8.GetString(Bytes.GetBytes(texto)), "");
        return PalavraCodificada().Replace(utf8, m =>
        {
            var conteudo = m.Groups["texto"].Value;
            if (m.Groups["modo"].Value.Equals("b", StringComparison.OrdinalIgnoreCase))
            {
                try { return Encoding.UTF8.GetString(Convert.FromBase64String(conteudo)); }
                catch (FormatException) { return m.Value; }
            }
            var bytes = new List<byte>();
            for (var i = 0; i < conteudo.Length; i++)
            {
                if (conteudo[i] == '_') bytes.Add((byte)' ');
                else if (conteudo[i] == '=' && i + 2 < conteudo.Length && byte.TryParse(conteudo.AsSpan(i + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
                {
                    bytes.Add(b);
                    i += 2;
                }
                else bytes.Add((byte)conteudo[i]);
            }
            return Encoding.UTF8.GetString([.. bytes]);
        });
    }

    /// <summary>
    /// Um trecho por <c>diff --git</c>, na ordem do patch (a mesma do <c>git apply --numstat</c>). O que vem antes do primeiro
    /// (cabeçalho do e-mail, estatística) fica de fora; patch sem <c>diff --git</c> vira um trecho só.
    /// </summary>
    public static IReadOnlyList<byte[]> Secoes(byte[] patch)
    {
        var texto = Bytes.GetString(patch);
        var inicios = new List<int>();
        for (var i = 0; i < texto.Length; i = texto.IndexOf('\n', i) is var fim and >= 0 ? fim + 1 : texto.Length)
            if (string.CompareOrdinal(texto, i, "diff --git ", 0, 11) == 0) inicios.Add(i);
        if (inicios.Count == 0) return [patch];
        var secoes = new List<byte[]>();
        for (var i = 0; i < inicios.Count; i++)
        {
            var fim = i + 1 < inicios.Count ? inicios[i + 1] : texto.Length;
            secoes.Add(Bytes.GetBytes(SemAssinatura(texto[inicios[i]..fim])));
        }
        return secoes;
    }

    // Entre um patch e o próximo do mbox ficam a assinatura ("-- " e a versão do git) e a linha "From <hash>" seguinte.
    static string SemAssinatura(string secao)
    {
        var from = LinhaFromNoMeio().Match(secao);
        if (from.Success) secao = secao[..from.Index];
        var assinatura = secao.LastIndexOf("\n-- \n", StringComparison.Ordinal);
        if (assinatura < 0) assinatura = secao.LastIndexOf("\n-- \r\n", StringComparison.Ordinal);
        return assinatura >= 0 ? secao[..(assinatura + 1)] : secao;
    }

    /// <summary>O que o cabeçalho do trecho diz: arquivo novo, excluído, binário.</summary>
    public static (bool Novo, bool Excluido, bool Binario) Tipo(byte[] secao)
    {
        var texto = Bytes.GetString(secao);
        var corpo = texto.IndexOf("\n@@", StringComparison.Ordinal) is var hunk and >= 0 ? texto[..hunk] : texto;
        return (corpo.Contains("\nnew file mode ", StringComparison.Ordinal), corpo.Contains("\ndeleted file mode ", StringComparison.Ordinal),
            corpo.Contains("\nGIT binary patch", StringComparison.Ordinal) || corpo.Contains("\nBinary files ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Lê <c>git apply --numstat -z</c>: "adições TAB remoções TAB caminho NUL"; no renome o caminho vem vazio e os dois nomes
    /// seguem em entradas próprias (antigo, novo). Binário tem "-" nas contagens.
    /// </summary>
    public static IReadOnlyList<(string Caminho, string? Antigo, int? Adicoes, int? Remocoes)> LerNumstat(string saida)
    {
        var lista = new List<(string, string?, int?, int?)>();
        var partes = saida.Split('\0');
        for (var i = 0; i < partes.Length; i++)
        {
            var campos = partes[i].TrimStart('\n', '\r').Split('\t', 3);
            if (campos.Length < 3) continue;
            int? Contagem(string valor) => int.TryParse(valor, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
            var (adicoes, remocoes) = (Contagem(campos[0]), Contagem(campos[1]));
            if (campos[2].Length > 0)
            {
                lista.Add((campos[2], null, adicoes, remocoes));
                continue;
            }
            if (i + 2 >= partes.Length) break;
            lista.Add((partes[i + 2], partes[i + 1], adicoes, remocoes));
            i += 2;
        }
        return lista;
    }

    /// <summary>Arquivos que o <c>git apply --check</c> recusou: "error: caminho: motivo" (o "patch failed: x:linha" não conta).</summary>
    public static IReadOnlySet<string> Recusados(string erro, IEnumerable<string> caminhos)
    {
        var linhas = erro.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        return caminhos.Where(c => linhas.Any(l => l.StartsWith($"error: {c}: ", StringComparison.Ordinal))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Arquivos que o <c>git apply --3way</c> diz ter aplicado "with conflicts" (no --check, os que dariam conflito).</summary>
    public static IReadOnlySet<string> ComConflito(string erro) => Aplicados(erro, "with conflicts");

    /// <summary>Arquivos que só entraram pelo merge em 3 vias, sem conflito.</summary>
    public static IReadOnlySet<string> EmTresVias(string erro) => Aplicados(erro, "cleanly");

    static HashSet<string> Aplicados(string erro, string como) =>
        AplicadoEm().Matches(erro).Where(m => m.Groups["como"].Value == como).Select(m => m.Groups["caminho"].Value).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"^diff --git [^\r\n]*\r\n", RegexOptions.Multiline)]
    private static partial Regex CabecalhoComCrLf();

    [GeneratedRegex(@"^From [0-9a-f]{40}([0-9a-f]{24})? ")]
    private static partial Regex LinhaFrom();

    [GeneratedRegex(@"\nFrom [0-9a-f]{40}([0-9a-f]{24})? ")]
    private static partial Regex LinhaFromNoMeio();

    [GeneratedRegex(@"^\[PATCH[^\]]*\]\s*")]
    private static partial Regex Prefixo();

    [GeneratedRegex(@"=\?utf-8\?(?<modo>[qb])\?(?<texto>[^?]*)\?=", RegexOptions.IgnoreCase)]
    private static partial Regex PalavraCodificada();

    // Espaço entre duas palavras codificadas não faz parte do texto (RFC 2047).
    [GeneratedRegex(@"(?<=\?=)\s+(?==\?utf-8\?)", RegexOptions.IgnoreCase)]
    private static partial Regex EntrePalavras();

    [GeneratedRegex(@"Applied patch to '(?<caminho>[^']+)' (?<como>with conflicts|cleanly)\.")]
    private static partial Regex AplicadoEm();
}
