using System.Text.RegularExpressions;
using GitStation.Core.Historico;

namespace GitStation.Core.Operacoes.BuscarCommit;

/// <param name="Termo">Trecho da mensagem ou hash (7 caracteres ou mais).</param>
/// <param name="Fetch">Atualiza as refs antes de procurar.</param>
/// <param name="MaximoDeCommits">Por projeto, na busca por mensagem.</param>
public sealed record OpcoesDeBuscaDeCommit(string Termo, bool Fetch = false, int MaximoDeCommits = 20);

public sealed record CommitAchado(CommitResumido Commit, IReadOnlyList<string> Branches);

public sealed record ResultadoDeBuscaDeCommit(IReadOnlyList<CommitAchado> Achados);

/// <summary>Procura por hash e por mensagem (sem diferenciar maiúsculas), em todas as branches de cada projeto.</summary>
public sealed class BuscarCommitEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, LeitorDeHistorico historico)
    : OperacaoEmLote<OpcoesDeBuscaDeCommit, ResultadoDeBuscaDeCommit>(projetos, dialogos, progresso)
{
    public override string Id => "git.buscar-commit";

    public override string Nome => Mensagens.Ler("BuscarCommitNome");

    protected override Erro? Validar(OpcoesDeBuscaDeCommit opcoes, IReadOnlyList<Projeto> alvo) =>
        string.IsNullOrWhiteSpace(opcoes.Termo) ? new Erro(Mensagens.Ler("BuscarCommitInforme")) : base.Validar(opcoes, alvo);

    protected override async Task<ResultadoDoProjeto<ResultadoDeBuscaDeCommit>> ExecutarEmProjeto(Projeto projeto, OpcoesDeBuscaDeCommit opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var termo = opcoes.Termo.Trim();
        var aviso = opcoes.Fetch ? await AtualizarReferenciasAsync(repo, cancelar) : null;
        cancelar.ThrowIfCancellationRequested();

        var hashes = new List<string>();
        if (Regex.IsMatch(termo, "^[0-9a-fA-F]{7,}$"))
        {
            var exato = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Argumento(termo + "^{commit}"), cancelar);
            if (exato.Sucesso && exato.PrimeiraLinha().Trim() is { Length: > 0 } hash) hashes.Add(hash);
        }

        var args = Git.Em(repo).Comando("log").Opcao("--all").Opcao("-i").Opcao("--fixed-strings")
            .Opcao($"--max-count={opcoes.MaximoDeCommits}").Opcao("--grep=" + termo).Opcao("--format=%H").ComTimeout(ConsultasGit.TempoLongo);
        var log = await git.ExecutarAsync(args, cancelar);
        if (!log.EhOk) return ResultadoDoProjeto<ResultadoDeBuscaDeCommit>.Falha(log.Erro);
        hashes.AddRange(log.Valor.Linhas().Except(hashes));

        var commits = await historico.LerCommitsAsync(repo, hashes, "format:%d/%m/%Y %H:%M", cancelar);
        var branches = await historico.BranchesDosCommitsAsync(repo, hashes, cancelar: cancelar);
        List<CommitAchado> achados = [.. commits.Select(c => new CommitAchado(c, branches[c.Hash]))];
        var total = Plural.De(achados.Count, "Commits");
        return aviso is null ? ResultadoDoProjeto<ResultadoDeBuscaDeCommit>.Ok(new(achados), total)
            : ResultadoDoProjeto<ResultadoDeBuscaDeCommit>.Aviso($"{total} · {aviso}", new(achados));
    }

    async Task<string?> AtualizarReferenciasAsync(string repo, CancellationToken cancelar)
    {
        var remotos = await git.ExecutarAsync(Git.Em(repo).Comando("remote"), cancelar);
        if (!remotos.EhOk) return Mensagens.Formatar("BuscarCommitFetchFalhou", remotos.Erro.Causa);
        if (string.IsNullOrWhiteSpace(remotos.Valor.Texto)) return Mensagens.Ler("BuscarCommitSemRemoto");

        var fetch = await git.ExecutarAsync(Git.Em(repo).Comando("fetch").Opcao("--all").Opcao("--prune")
            .Opcao("--quiet").ComTimeout(ConsultasGit.TempoLongo), cancelar);
        return fetch.EhOk ? null : Mensagens.Formatar("BuscarCommitFetchFalhou", fetch.Erro.Causa);
    }
}
