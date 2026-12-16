using GitStation.Core.Operacoes.Commit;
using GitStation.Core.Operacoes.ComDevelop;
using GitStation.Core.Operacoes.DesfazerCommit;
using GitStation.Core.Operacoes.DefinirOrigin;
using GitStation.Core.Operacoes.Diagnostico;
using GitStation.Core.Operacoes.Excluir;
using GitStation.Core.Operacoes.Ferramentas;
using GitStation.Core.Operacoes.Limpeza;
using GitStation.Core.Operacoes.Push;
using GitStation.Core.Operacoes.Renomear;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.Core.Operacoes;

/// <summary>Registro das operações do módulo de operações em lote (commit, push, branches, limpeza, ferramentas…).</summary>
public static class OperacoesDeLoteExtensions
{
    public static IServiceCollection AddOperacoesDeLote(this IServiceCollection servicos) =>
        servicos
            .AddSingleton<EnvioParaOrigin>()
            .AddSingleton<CommitEmLote>()
            .AddSingleton<AmendEmProjeto>()
            .AddSingleton<Remotos.GerenciarRemotosEmProjeto>()
            .AddSingleton<PushEmLote>()
            .AddSingleton<ExclusorDeRefs>()
            .AddSingleton<ExcluirEmLote>()
            .AddSingleton<RenomearBranchEmLote>()
            .AddSingleton<ComDevelopEmLote>()
            .AddSingleton<Revert.RevertEmProjeto>()
            .AddSingleton<Reset.ResetEmProjeto>()
            .AddSingleton<Patch.LeitorDePatch>()
            .AddSingleton<Patch.AplicarPatch>()
            .AddSingleton<LimpezaEmLote>()
            .AddSingleton<DesfazerCommitEmLote>()
            .AddSingleton<DivergenciaEmLote>()
            .AddSingleton<ArquivosAlteradosEmLote>()
            .AddSingleton<CommitsNaoEnviadosEmLote>()
            .AddSingleton<TagEmMassaEmLote>()
            .AddSingleton<Tags.AtualizarTagsEmLote>()
            .AddSingleton<GitDoctorEmLote>()
            .AddSingleton<PushMultiRemotoEmLote>()
            .AddSingleton<DefinirOriginEmLote>()
            .AddSingleton<CopiaDosMarcados>();
}
