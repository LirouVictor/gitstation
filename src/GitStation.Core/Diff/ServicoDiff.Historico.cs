using GitStation.Core.Historico;

namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    public async Task<bool> LinhasLocaisCorrespondemAoCommitAsync(string repo, string revisao, string caminho, ArquivoTexto previa,
        CancellationToken cancelar = default)
    {
        var bruto = await LerObjetoAsync(repo, $"{revisao}:{caminho}", cancelar);
        return bruto.EhOk && !Codificacoes.Binario(bruto.Valor) && ArquivoTexto.De(bruto.Valor).Linhas.SequenceEqual(previa.Linhas, StringComparer.Ordinal);
    }
}
