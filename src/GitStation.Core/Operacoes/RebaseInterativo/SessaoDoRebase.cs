using GitStation.Core.Historico;
using System.Text;
using System.Text.Json;

namespace GitStation.Core.Operacoes.RebaseInterativo;

public enum SituacaoDoRebase { Concluido, Editar, Break, Conflito, ComandoFalhou, Parado, Abortado }

/// <param name="Feitos">Passos já aplicados, sem contar os descartados.</param>
/// <param name="Passo">Onde o rebase parou (Editar, Break, Conflito, comando).</param>
/// <param name="Arquivos">Arquivos em conflito.</param>
/// <param name="Backup">Branch de backup criada antes de começar, ou vazio.</param>
public sealed record EstadoDoRebase(SituacaoDoRebase Situacao, int Feitos, int Total, PassoDoPlano? Passo,
    IReadOnlyList<string> Arquivos, string Detalhe, string Backup)
{
    public bool Terminou => Situacao is SituacaoDoRebase.Concluido or SituacaoDoRebase.Abortado;
}

public sealed record OpcoesDoRebase(bool Backup = true, bool EnviarBackupAoOrigin = false);

/// <param name="MensagensEditadas">Mensagem final de cada commit que muda de mensagem, pelo commit que abre o grupo.</param>
public sealed record PedidoDeRebase(PreviaDoRebase Previa, IReadOnlyList<PassoDoPlano> Passos,
    IReadOnlyDictionary<string, string> MensagensEditadas, OpcoesDoRebase Opcoes);

/// <summary>
/// O que o app precisa para acompanhar um rebase que ele começou, gravado na pasta git do repositório
/// (<c>gitstation-rebase</c>). Sobrevive a fechar o app e sai quando o rebase termina ou é abortado.
/// </summary>
internal sealed record SessaoDoRebase(string Branch, string HeadOriginal, string Backup, bool BackupNoOrigin, IReadOnlyList<CommitResumido> Commits,
    IReadOnlyList<PassoDoPlano> Passos)
{
    internal const string Pasta = "gitstation-rebase";
    const string Arquivo = "sessao.json";

    public static SessaoDoRebase? Ler(string pasta)
    {
        try
        {
            var caminho = Path.Combine(pasta, Arquivo);
            return File.Exists(caminho) ? JsonSerializer.Deserialize<SessaoDoRebase>(File.ReadAllText(caminho, Encoding.UTF8)) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Gravar(string pasta) => File.WriteAllText(Path.Combine(pasta, Arquivo), JsonSerializer.Serialize(this), new UTF8Encoding(false));

    public static void Apagar(string pasta)
    {
        try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Linhas do arquivo de rebase do git. Reword e squash viram pick e fixup (o git não abre editor aqui); a mensagem final
    /// entra por um <c>exec git commit --amend -F</c> logo depois do último commit do grupo.
    /// </summary>
    public static IReadOnlyList<string> Todo(IReadOnlyList<PassoDoPlano> passos, ResultadoDoPlano resultado, string pasta)
    {
        var mensagens = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (final, i) in resultado.Commits.Select((c, i) => (c, i)).Where(t => t.c.MensagemMudou))
        {
            var arquivo = Path.Combine(pasta, $"mensagem-{i + 1}.txt");
            File.WriteAllText(arquivo, final.Mensagem + "\n", new UTF8Encoding(false));
            mensagens[final.Juntos.Count > 0 ? final.Juntos[^1].Hash : final.Hash] = arquivo;
        }

        var linhas = new List<string>();
        foreach (var passo in passos)
        {
            linhas.Add(passo.Acao switch
            {
                AcaoDoPasso.Exec => "exec " + passo.Comando,
                AcaoDoPasso.Break => "break",
                AcaoDoPasso.Reword => "pick " + passo.Hash,
                AcaoDoPasso.Squash => "fixup " + passo.Hash,
                _ => $"{TextoDoPlano.Palavra(passo.Acao)} {passo.Hash}",
            });
            if (passo.EhCommit && mensagens.TryGetValue(passo.Hash, out var mensagem)) linhas.Add("exec " + Emenda(mensagem));
        }
        return linhas;
    }

    static string Emenda(string arquivo) =>
        "git commit --amend --no-verify --allow-empty --cleanup=verbatim --quiet -F '"
        + arquivo.Replace('\\', '/').Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";

    /// <summary>Exec que o próprio app pôs no plano para gravar uma mensagem.</summary>
    public static bool EhEmenda(string comando) =>
        comando.StartsWith("git commit --amend --no-verify", StringComparison.Ordinal) && comando.Contains('/' + Pasta + '/', StringComparison.Ordinal);
}

/// <summary>O plano de um rebase em andamento, para a tela retomar o acompanhamento depois de reaberta.</summary>
public sealed record PlanoEmAndamento(string Branch, IReadOnlyList<CommitResumido> Commits, IReadOnlyList<PassoDoPlano> Passos);
