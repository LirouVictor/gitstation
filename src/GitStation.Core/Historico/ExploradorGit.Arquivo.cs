using GitStation.Core.Repos;

namespace GitStation.Core.Historico;

/// <summary>Blame e histórico de um arquivo numa revisão (Explorador do repositório).</summary>
public sealed partial class ExploradorGit
{
    const long LimiteDoBlame = 8 * 1024 * 1024;

    /// <summary>
    /// Blame com os dados de cada commit (autor, data, resumo) e o conteúdo do arquivo na revisão, para o editor mostrar com
    /// sintaxe. A mensagem inteira de cada commit vem num segundo comando (o blame só traz o resumo).
    /// </summary>
    public async Task<Resultado<BlameDoArquivo>> BlameAsync(string repo, string revisao, string caminho, CancellationToken cancelar = default)
    {
        var conteudo = await LerNaRevisaoAsync(repo, revisao, caminho, cancelar);
        if (!conteudo.EhOk) return Resultado.Falha<BlameDoArquivo>(conteudo.Erro);
        cancelar.ThrowIfCancellationRequested();
        var leitura = await LerBlocosDeBlameAsync(repo, revisao, caminho, cancelar);
        if (!leitura.EhOk) return Resultado.Falha<BlameDoArquivo>(leitura.Erro);
        cancelar.ThrowIfCancellationRequested();
        var blocos = leitura.Valor;
        var mensagens = await MensagensAsync(repo, blocos.Select(b => b.Commit.Hash).Distinct(), cancelar);
        cancelar.ThrowIfCancellationRequested();
        return Resultado.Ok(new BlameDoArquivo(caminho, revisao, conteudo.Valor, blocos, mensagens));
    }

    internal async Task<Resultado<IReadOnlyList<BlocoDeBlame>>> LerBlocosDeBlameAsync(string repo, string revisao, string caminho, CancellationToken cancelar)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("blame").Opcao("--incremental").Opcao("--root")
            .Argumento(revisao).Caminhos([caminho]), cancelar);
        cancelar.ThrowIfCancellationRequested();
        return saida.Mapear(s => LeitorDeBlame.Ler(s.Texto));
    }

    /// <summary>Commits que mexeram no arquivo até a revisão, seguindo renomes, com linhas adicionadas e removidas.</summary>
    public async Task<Resultado<IReadOnlyList<CommitDoArquivo>>> HistoricoDoArquivoAsync(string repo, string revisao, string caminho,
        int limite = 500, CancellationToken cancelar = default)
    {
        var saida = await git.ExecutarAsync(Git.Em(repo).Config("core.literalPathspecs", "true").Comando("log").Opcao("--follow").Opcao("-M")
            .Opcao($"-{limite}").Opcao($"--format={LeitorDoHistoricoDoArquivo.Formato}").Opcao("--raw").Opcao("--numstat").Opcao("-z")
            .Argumento(revisao).Caminhos([caminho]), cancelar);
        return saida.Mapear(s => LeitorDoHistoricoDoArquivo.Ler(s.Texto, caminho));
    }

    async Task<Resultado<byte[]>> LerNaRevisaoAsync(string repo, string revisao, string caminho, CancellationToken cancelar)
    {
        var objeto = $"{revisao}:{caminho}";
        var comando = Git.Em(repo).Comando("cat-file");
        var tamanho = await git.ExecutarAsync(comando.Opcao("-s").Argumento(objeto), cancelar);
        if (!tamanho.EhOk) return Resultado.Falha<byte[]>(tamanho.Erro);
        if (!long.TryParse(tamanho.Valor.Texto.Trim(), out var bytes) || bytes > LimiteDoBlame)
            return Resultado.Falha<byte[]>(Mensagens.Ler("ArquivoGrandeParaBlame"));
        cancelar.ThrowIfCancellationRequested();
        return (await git.ExecutarAsync(comando.Argumento("blob").Argumento(objeto), cancelar)).Mapear(s => s.Saida);
    }

    /// <summary>Mensagem completa de cada commit (pela entrada padrão: arquivo antigo tem centenas de commits no blame).</summary>
    async Task<IReadOnlyDictionary<string, string>> MensagensAsync(string repo, IEnumerable<string> hashes, CancellationToken cancelar)
    {
        var lista = hashes.ToArray();
        if (lista.Length == 0) return new Dictionary<string, string>();
        var entrada = System.Text.Encoding.ASCII.GetBytes(string.Join('\n', lista) + "\n");
        var saida = await git.ExecutarAsync(Git.Em(repo).Comando("log").Opcao("--no-walk=unsorted").Opcao("--stdin")
            .Opcao("--format=%H%x00%B%x1e").ComEntrada(entrada), cancelar);
        if (!saida.EhOk) return new Dictionary<string, string>();
        var mensagens = new Dictionary<string, string>();
        foreach (var registro in saida.Valor.Texto.Split('\x1e'))
        {
            var partes = registro.TrimStart('\n', '\r').Split('\0', 2);
            if (partes.Length == 2 && partes[0].Length >= 7) mensagens[partes[0]] = partes[1].Trim();
        }
        return mensagens;
    }
}
