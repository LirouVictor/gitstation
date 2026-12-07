using GitStation.Core.Operacoes.Excluir;

namespace GitStation.Core.CherryPick;

/// <summary>
/// O backup da fila é temporário: quando a fila termina, sai o de cada projeto que teve todos os commits aplicados ou pulados.
/// Só apaga a branch que continua no commit em que foi criada e que não está em uso; o resto fica, com o motivo no relatório.
/// </summary>
public sealed class BackupsDaFila(IGit git)
{
    enum Desfecho { Removido, JaApagado, Mantido }

    /// <summary>Uma linha por projeto com backup ("removido" ou "mantido: motivo"). Fila que não terminou não mexe em nada.</summary>
    public async Task<IReadOnlyList<ObservacaoDoLote>> RemoverAsync(FilaDeCherryPick fila, CancellationToken cancelar = default)
    {
        if (fila.Estado != EstadoDaFila.Concluida) return [];
        var relatorio = new List<ObservacaoDoLote>();
        foreach (var (repo, nome) in fila.Backups.ToList())
        {
            var itens = fila.Itens.Where(i => string.Equals(i.Caminho, repo, StringComparison.OrdinalIgnoreCase)).ToList();
            var projeto = itens.FirstOrDefault()?.Projeto ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(repo));
            var (desfecho, motivo) = itens.All(i => i.Estado is EstadoDoItem.Aplicado or EstadoDoItem.Pulado)
                ? await ApagarAsync(repo, nome, fila.CommitsDosBackups.GetValueOrDefault(repo), cancelar)
                : (Desfecho.Mantido, Mensagens.Ler("FilaBackupIncompleto"));
            if (desfecho == Desfecho.Mantido)
            {
                relatorio.Add(new(Mensagens.Formatar("FilaBackupMantido", projeto, nome, motivo), Situacao.Aviso));
                continue;
            }
            fila.Backups.Remove(repo);
            fila.CommitsDosBackups.Remove(repo);
            relatorio.Add(new(Mensagens.Formatar(desfecho == Desfecho.Removido ? "FilaBackupRemovido" : "FilaBackupJaApagado", projeto, nome)));
        }
        return relatorio;
    }

    async Task<(Desfecho, string)> ApagarAsync(string repo, string nome, string? commit, CancellationToken cancelar)
    {
        if (string.IsNullOrEmpty(commit)) return Mantido("FilaBackupSemCommit");
        if (!ConsultasGit.EhRepositorio(repo)) return Mantido("FilaBackupSemPasta");
        var referencia = "refs/heads/" + nome;
        var lido = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options").Argumento(referencia), cancelar);
        var atual = lido.Sucesso ? lido.PrimeiraLinha().Trim() : "";
        if (atual.Length == 0) return (Desfecho.JaApagado, "");
        if (!string.Equals(atual, commit, StringComparison.OrdinalIgnoreCase)) return Mantido("FilaBackupMudou");
        if (await BranchEmUso.VerificarAsync(git, repo, referencia, cancelar)) return Mantido("FilaBackupEmUso");
        // Com o commit esperado, o git recusa se a branch andou entre a conferência e a exclusão.
        var apagar = Git.Em(repo).Comando("update-ref").Opcao("--no-deref").Opcao("-d").Caminhos([referencia, commit]);
        if (!(await git.ExecutarBrutoAsync(apagar, cancelar)).Sucesso) return Mantido("FilaBackupGitRecusou");
        await git.ExecutarBrutoAsync(Git.Em(repo).Comando("config").Opcao("--local").Opcao("--remove-section").Caminhos(["branch." + nome]), cancelar);
        return (Desfecho.Removido, "");
    }

    static (Desfecho, string) Mantido(string chave) => (Desfecho.Mantido, Mensagens.Ler(chave));
}
