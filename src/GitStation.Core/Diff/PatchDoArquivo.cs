using System.Text;

namespace GitStation.Core.Diff;

public static class PatchDoArquivo
{
    public static string Criar(ArquivoAlterado arquivo, ModeloDiff modelo)
    {
        var a = Citar("a/" + (arquivo.Antigo ?? arquivo.Caminho));
        var b = Citar("b/" + arquivo.Caminho);
        var texto = new StringBuilder($"diff --git {a} {b}\n");
        if (modelo.Novo) texto.Append("new file mode 100644\n");
        if (modelo.Excluido) texto.Append("deleted file mode 100644\n");
        texto.Append(System.Globalization.CultureInfo.InvariantCulture, $"--- {(modelo.Novo ? "/dev/null" : a)}\n+++ {(modelo.Excluido ? "/dev/null" : b)}\n");
        if (modelo.Esq.Count + modelo.Dir.Count == 0) return texto.ToString();
        texto.Append(System.Globalization.CultureInfo.InvariantCulture, $"@@ -{(modelo.Esq.Count == 0 ? 0 : 1)},{modelo.Esq.Count} +{(modelo.Dir.Count == 0 ? 0 : 1)},{modelo.Dir.Count} @@\n");
        foreach (var s in modelo.Segmentos)
        {
            for (var i = 0; i < s.ELen; i++) Linha(s.Igual ? ' ' : '-', modelo.Esquerda!, s.EIni + i);
            if (!s.Igual)
                for (var i = 0; i < s.DLen; i++) Linha('+', modelo.Direita!, s.DIni + i);
        }
        return texto.ToString();

        void Linha(char prefixo, ArquivoTexto fonte, int i)
        {
            texto.Append(prefixo);
            if (i == 0 && fonte.TemBom) texto.Append('\uFEFF');
            texto.Append(fonte.Linhas[i]).Append(fonte.Fins[i] switch
            {
                FimDeLinha.CrLf => "\r\n", FimDeLinha.Lf => "\n", _ => "\n\\ No newline at end of file\n"
            });
        }
    }

    static string Citar(string nome) => "\"" + nome.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\t", "\\t").Replace("\n", "\\n") + "\"";
}
