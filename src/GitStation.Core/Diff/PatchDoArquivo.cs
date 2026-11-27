using System.Text;

namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    public async Task<Resultado<string>> ObterPatchAsync(string repo, ArquivoAlterado arquivo, ModeloDiff modelo,
        EscopoDoDiff escopo, RevisoesDoDiff? revisoes = null)
    {
        // O modelo local usa os filtros de checkout. O patch de um arquivo rastreado precisa dos bytes do índice.
        if (revisoes is not null || modelo.Novo)
            return Resultado.Ok(PatchDoArquivo.Criar(arquivo, modelo));

        var args = Git.Em(repo).Opcao("--literal-pathspecs").Comando("diff").Opcao("--no-ext-diff").Opcao("--no-textconv")
            .Opcao("--no-color").Opcao("--src-prefix=a/").Opcao("--dst-prefix=b/");
        if (escopo == EscopoDoDiff.Staging) args = args.Opcao("--cached");
        if (escopo == EscopoDoDiff.Todas) args = args.Argumento("HEAD");
        var saida = await git.ExecutarAsync(args.Caminhos(arquivo.Antigo is { } antigo ? [antigo, arquivo.Caminho] : [arquivo.Caminho]));
        if (!saida.EhOk) return Resultado.Falha<string>(saida.Erro);
        var atual = await MontarLocalAsync(repo, arquivo, escopo);
        if (!atual.EhOk) return Resultado.Falha<string>(atual.Erro);
        if (!Igual(modelo.Esquerda, atual.Valor.Esquerda) || !Igual(modelo.Direita, atual.Valor.Direita))
            return Resultado.Falha<string>("O conteúdo mudou desde a abertura. Atualize o diff antes de copiar.");
        var bytes = saida.Valor.Saida;
        return bytes.Length == 0 ? Resultado.Falha<string>("O Git não encontrou alterações neste escopo. Atualize o diff.")
            : Resultado.Ok(Codificacoes.Detectar(bytes).GetString(bytes));
    }
}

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
