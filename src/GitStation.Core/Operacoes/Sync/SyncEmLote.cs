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

    public override string Nome => Mensagens.Ler("SyncNome");

    protected override async Task<ResultadoDoProjeto<ResultadoDeSync>> ExecutarEmProjeto(Projeto projeto, OpcoesDeSync opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        if (!ConsultasGit.EhRepositorio(repo)) return ResultadoDoProjeto<ResultadoDeSync>.Falha(Mensagens.Ler("PastaNaoEncontrada"));

        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return ResultadoDoProjeto<ResultadoDeSync>.Aviso(Mensagens.Ler("SyncDetached"));
        if ((await consultas.OperacaoEmAndamentoAsync(repo, cancelar)).Length > 0)
            return ResultadoDoProjeto<ResultadoDeSync>.Aviso(Mensagens.Ler("SyncEmAndamento"));

        var guardou = await guarda.GuardarAsync(repo, Mensagens.Formatar("SyncStash", $"{DateTime.Now:yyyyMMdd-HHmmss}"), cancelar);
        if (!guardou.EhOk) return ResultadoDoProjeto<ResultadoDeSync>.Falha(new Erro(guardou.Erro.Causa, Mensagens.Ler("SyncPullNaoFeito")));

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
                RestauracaoDePendencias.AplicadoERemovido => Mensagens.Ler("SyncDevolvidas"),
                RestauracaoDePendencias.AplicadoMantido => Mensagens.Ler("SyncDevolvidasNaLista"),
                _ => Mensagens.Ler("SyncContinuamNoStash"),
            };
            return ResultadoDoProjeto<ResultadoDeSync>.Falha(new Erro(Mensagens.Ler("SyncPullFalhou"), string.Join(' ', pull.Erro.ToString(), nota).Trim()), new(guardou));
        }

        if (devolucao == RestauracaoDePendencias.NaoAplicado)
            return ResultadoDoProjeto<ResultadoDeSync>.Falha(
                new Erro(Mensagens.Ler("SyncPullOkSemStash"), Mensagens.Ler("SyncContinuamNoStash")), new(guardou));

        if (devolucao == RestauracaoDePendencias.AplicadoMantido)
            return ResultadoDoProjeto<ResultadoDeSync>.Aviso(Mensagens.Formatar("SyncAtualizadaNaLista", branch), new(guardou));

        return ResultadoDoProjeto<ResultadoDeSync>.Ok(new(guardou), Mensagens.Formatar("SyncAtualizada", branch) + (guardou ? Mensagens.Ler("SyncPreservadas") : ""));
    }
}
