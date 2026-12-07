using GitStation.Core.Historico;
using GitStation.Core.Diff;

namespace GitStation.Core.CherryPick;

public sealed record ArquivoDoCommit(string Caminho, string Estado, string Adicoes, string Remocoes)
{
    public string Extensao => Path.GetExtension(Caminho);
}

public sealed record DetalhesDoCommit(string Hash, string Mensagem, IReadOnlyList<ArquivoDoCommit> Arquivos);

/// <summary>Painel de detalhes do commit: mensagem inteira e arquivos alterados (com +/-).</summary>
public sealed class LeitorDeDetalhes(IGit git)
{
    public async Task<DetalhesDoCommit> LerAsync(string repo, string hash, CancellationToken cancelar = default)
    {
        var mensagem = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("log").Opcao("-1").Opcao("--format=%B").Argumento(hash), cancelar)).Texto.Trim();
        var args = ServicoDiff.CompararCommit(repo).Opcao("--no-renames").Opcao("-z");
        var lerEstados = git.ExecutarBrutoAsync(args.Opcao("--name-status").Argumento(hash), cancelar);
        var lerEstatisticas = git.ExecutarBrutoAsync(args.Opcao("--numstat").Argumento(hash), cancelar);
        await Task.WhenAll(lerEstados, lerEstatisticas);

        var estados = (await lerEstados).Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var porCaminho = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < estados.Length; i += 2)
            porCaminho[estados[i]] = estados[i - 1].Trim() switch
            {
                "A" => Mensagens.Ler("ArquivoAdicionado"),
                "D" => Mensagens.Ler("ArquivoExcluido"),
                "M" => Mensagens.Ler("ArquivoModificado"),
                "T" => Mensagens.Ler("ArquivoTipoAlterado"),
                var codigo => codigo,
            };

        var arquivos = new List<ArquivoDoCommit>();
        foreach (var linha in (await lerEstatisticas).Texto.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = linha.Split('\t', 3);
            if (p.Length == 3)
                arquivos.Add(new(p[2], porCaminho.GetValueOrDefault(p[2], ""), p[0].Trim(), p[1]));
        }
        return new(hash, mensagem, arquivos);
    }

    /// <summary>Linha do assunto, pronta para a fila.</summary>
    public static ItemDaFila ParaItem(Projeto projeto, CommitLinha commit, string origem) => new()
    {
        Projeto = projeto.Nome,
        Caminho = projeto.Caminho,
        Hash = commit.Hash,
        Curto = commit.Curto,
        Assunto = commit.Assunto,
        Autor = commit.Autor,
        Data = commit.Data.ToString("g", System.Globalization.CultureInfo.CurrentCulture),
        Origem = origem,
    };
}
