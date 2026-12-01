using GitStation.Core.Operacoes.Pull;

namespace GitStation.Core.Operacoes.Sync;

public sealed record OpcoesDeSync;

/// <param name="GuardouPendencias">Havia alterações locais, que passaram pelo stash.</param>
public sealed record ResultadoDeSync(bool GuardouPendencias);

/// <summary>Stash, pull e stash pop, sem perder alterações locais.</summary>
public sealed class SyncEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, GuardaDePendencias guarda)
    : OperacaoEmLote<OpcoesDeSync, ResultadoDeSync>(projetos, dialogos, progresso)
{
    public const string IdDaAcao = "git.sync";
    public const string NomeDaAcao = "Pull com stash";

    public override string Id => IdDaAcao;

    public override string Nome => NomeDaAcao;

    protected override async Task<ResultadoDoProjeto<ResultadoDeSync>> ExecutarEmProjeto(Projeto projeto, OpcoesDeSync opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (!ConsultasGit.EhRepositorio(repo)) return ResultadoDoProjeto<ResultadoDeSync>.Falha("pasta não encontrada");

        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return ResultadoDoProjeto<ResultadoDeSync>.Aviso("detached HEAD - faça checkout de uma branch");
        if ((await consultas.OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0)
            return ResultadoDoProjeto<ResultadoDeSync>.Aviso("há uma operação em andamento - conclua ou aborte antes");

        var guardou = await guarda.GuardarAsync(repo, $"GitStation: pull com stash {DateTime.Now:yyyyMMdd-HHmmss}", cancelar);
        if (!guardou.EhOk) return ResultadoDoProjeto<ResultadoDeSync>.Falha(new Erro(guardou.Erro.Causa, "O pull não foi feito."));

        var pull = await git.ExecutarAsync(PullEmLote.Comando(repo), cancelar);
        var devolucao = guardou.Valor is { } hash ? await guarda.DevolverAsync(repo, hash) : RestauracaoDePendencias.AplicadoERemovido;
        return Desfecho(branch, guardou.Valor is not null, pull, devolucao);
    }

    static ResultadoDoProjeto<ResultadoDeSync> Desfecho(string branch, bool guardou, Resultado<SaidaProcesso> pull, RestauracaoDePendencias devolucao)
    {
        if (!pull.EhOk)
        {
            var nota = !guardou ? "" : devolucao switch
            {
                RestauracaoDePendencias.AplicadoERemovido => "Suas alterações locais foram devolvidas.",
                RestauracaoDePendencias.AplicadoMantido => "As alterações foram devolvidas e a entrada continua na lista de stashes.",
                _ => "Suas alterações continuam no stash (git stash list).",
            };
            return ResultadoDoProjeto<ResultadoDeSync>.Falha(new Erro("pull falhou", string.Join(' ', pull.Erro.ToString(), nota).Trim()), new(guardou));
        }

        if (devolucao == RestauracaoDePendencias.NaoAplicado)
            return ResultadoDoProjeto<ResultadoDeSync>.Falha(
                new Erro("pull ok, mas não foi possível restaurar o stash", "Suas alterações continuam no stash (git stash list)."), new(guardou));

        if (devolucao == RestauracaoDePendencias.AplicadoMantido)
            return ResultadoDoProjeto<ResultadoDeSync>.Aviso($"{branch} atualizada e alterações devolvidas. A entrada continua na lista de stashes.", new(guardou));

        return ResultadoDoProjeto<ResultadoDeSync>.Ok(new(guardou), $"{branch} atualizada" + (guardou ? " (suas alterações locais foram preservadas)" : ""));
    }
}
