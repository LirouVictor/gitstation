using System.Text;
using GitStation.Core.Diff;

namespace GitStation.Core.Interacao;

/// <summary>
/// Uma linha do <c>git status --short</c> mostrada na decisão de conflito: código XY, caminho relativo (o novo, nas renomeadas)
/// e se o arquivo ainda está em conflito.
/// </summary>
public sealed record ArquivoDoConflito(string Codigo, string Caminho, bool EmConflito)
{
    /// <summary>Texto da etiqueta: o tipo de conflito ou, nos arquivos que já não estão em conflito, "sem conflito".</summary>
    public string Situacao => EmConflito ? ServicoConflito.Descricao(Codigo) : Mensagens.Ler("ConflitoArquivoSemConflito");

    /// <summary>
    /// Lê a saída de <c>git status --short</c>. Caminhos com acento, aspas ou espaço vêm entre aspas e com escapes em octal
    /// (core.quotePath); renomeadas vêm como "antigo -> novo". Os arquivos em conflito ficam primeiro, na ordem do git.
    /// </summary>
    public static IReadOnlyList<ArquivoDoConflito> Ler(string statusCurto)
    {
        var lista = new List<ArquivoDoConflito>();
        foreach (var linha in statusCurto.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (linha.Length < 4 || linha.StartsWith("##", StringComparison.Ordinal) || linha[2] != ' ') continue;
            var codigo = linha[..2];
            var caminho = LerCaminho(linha[3..], renomeado: codigo[0] is 'R' or 'C' || codigo[1] is 'R' or 'C');
            if (caminho.Length > 0) lista.Add(new(codigo, caminho, ArquivoAlterado.Classificar(codigo) == TipoAlteracao.EmConflito));
        }
        return [.. lista.OrderBy(a => !a.EmConflito)];
    }

    static string LerCaminho(string resto, bool renomeado)
    {
        if (!renomeado) return Desfazer(resto);
        var fim = resto.StartsWith('"') ? FimDasAspas(resto) : -1;
        var seta = resto.IndexOf(" -> ", fim < 0 ? 0 : fim, StringComparison.Ordinal);
        return Desfazer(seta < 0 ? resto : resto[(seta + 4)..]);
    }

    static int FimDasAspas(string texto)
    {
        for (var i = 1; i < texto.Length; i++)
        {
            if (texto[i] == '\\') i++;
            else if (texto[i] == '"') return i + 1;
        }
        return texto.Length;
    }

    /// <summary>Tira as aspas do git e desfaz os escapes; os octais são bytes de UTF-8.</summary>
    internal static string Desfazer(string caminho)
    {
        if (caminho.Length < 2 || caminho[0] != '"' || caminho[^1] != '"') return caminho;
        var bytes = new List<byte>();
        for (var i = 1; i < caminho.Length - 1; i++)
        {
            var c = caminho[i];
            if (c != '\\' || i + 1 >= caminho.Length - 1) { bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString())); continue; }
            var e = caminho[++i];
            if (e is >= '0' and <= '7' && i + 2 < caminho.Length - 1)
            {
                bytes.Add(Convert.ToByte(caminho.Substring(i, 3), 8));
                i += 2;
                continue;
            }
            bytes.Add(e switch { 'n' => (byte)'\n', 't' => (byte)'\t', 'r' => (byte)'\r', 'a' => 7, 'b' => 8, 'f' => 12, 'v' => 11, _ => (byte)e });
        }
        return Encoding.UTF8.GetString([.. bytes]);
    }
}
