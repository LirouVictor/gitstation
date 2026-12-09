using System.Text;
using System.Text.Json;
using GitStation.Core.Operacoes.Checkout;

namespace GitStation.Core.Estado;

public static class ArquivoDeVersao
{
    public static Task<string> LerDoHeadAsync(IGit git, Projeto projeto, CancellationToken cancelar = default) =>
        LerDaRevisaoAsync(git, projeto, "HEAD", cancelar);

    internal static async Task<string> LerDaRevisaoAsync(IGit git, Projeto projeto, string revisao, CancellationToken cancelar)
    {
        if (projeto.FonteDaVersao is not { } fonte || !Valido(fonte.Arquivo)) return "";
        var objeto = revisao + ":" + fonte.Arquivo.Replace('\\', '/');
        var comando = Git.Em(projeto.Caminho).Comando("cat-file");
        var tamanho = await git.ExecutarBrutoAsync(comando.Opcao("-s").Argumento(objeto), cancelar);
        if (!tamanho.Sucesso || !long.TryParse(tamanho.Texto, out var bytes) || bytes > 1024 * 1024) return "";
        var arquivo = await git.ExecutarBrutoAsync(comando.Argumento("blob").Argumento(objeto), cancelar);
        return arquivo.Sucesso ? Ler(fonte, arquivo.Saida) : "";
    }

    public static bool Valido(string caminho) => !string.IsNullOrWhiteSpace(caminho) && !Path.IsPathRooted(caminho)
        && !caminho.Contains(':') && !caminho.Replace('\\', '/').Split('/').Any(p => p is "" or "." or "..");

    public static string Ler(FonteDaVersao fonte, byte[] bytes)
    {
        if (fonte.Propriedade.Length == 0)
            return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').Split('\n', 2)[0].Trim();
        if (!fonte.Arquivo.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return AlinhamentoDeCheckout.LerPropriedade(bytes, fonte.Propriedade) ?? "";
        try
        {
            using var documento = JsonDocument.Parse(bytes);
            var valor = documento.RootElement;
            foreach (var parte in fonte.Propriedade.Split('/'))
                if (valor.ValueKind != JsonValueKind.Object || !valor.TryGetProperty(parte, out valor)) return "";
            return valor.ValueKind is JsonValueKind.String or JsonValueKind.Number ? valor.ToString().Trim() : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }
}
