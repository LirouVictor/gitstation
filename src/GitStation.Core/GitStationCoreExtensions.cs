using GitStation.Core.CherryPick;
using GitStation.Core.Estado;
using GitStation.Core.Saida;
using GitStation.Core.Operacoes;
using GitStation.Core.Historico;
using GitStation.Core.Operacoes.BuscarCommit;
using GitStation.Core.Operacoes.Checkout;
using GitStation.Core.Operacoes.CherryPick;
using GitStation.Core.Operacoes.CriarBranch;
using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Fetch;
using GitStation.Core.Operacoes.Pull;
using GitStation.Core.Operacoes.Rebase;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Operacoes.Status;
using GitStation.Core.Operacoes.Sync;
using GitStation.Core.Perfis;
using GitStation.Core.Protecao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GitStation.Core;

public static class GitStationCoreExtensions
{
    /// <summary>
    /// Liga o Core. O app registra antes (ou depois, com Replace) as implementações de tela:
    /// <see cref="IServicoDeDialogos"/>, <see cref="IServicoDeJanelas"/>, <see cref="IProgresso"/>,
    /// <see cref="IPerfilAtual"/>, <see cref="IResolvedorDeConflitos"/>. Os padrões abaixo só existem para o app subir e para testes.
    /// </summary>
    public static IServiceCollection AddGitStationCore(this IServiceCollection servicos, PastaDeDados? pasta = null)
    {
        servicos.AddSingleton(pasta ?? PastaDeDados.Padrao());
        servicos.AddSingleton<IProcessoRunner, ProcessoRunner>();
        servicos.TryAddSingleton<IAmbienteSsh>(sp => new AmbienteSsh(sp.GetRequiredService<IProcessoRunner>()));
        servicos.AddSingleton<IGit, GitExecutor>();
        servicos.TryAddSingleton<IConfiguracaoDeProjetos>(sp => new ConfiguracaoDeProjetos(sp.GetRequiredService<PastaDeDados>()));
        servicos.TryAddSingleton<IModoBeta>(sp => sp.GetRequiredService<IConfiguracaoDeProjetos>());
        servicos.TryAddSingleton<IProjetos, ProjetosConfigurados>();
        servicos.TryAddSingleton<IProgresso>(sp => sp.GetRequiredService<CoordenadorDeOperacoes>());
        servicos.TryAddSingleton(sp => new ServicoDePerfis(sp.GetRequiredService<PastaDeDados>()));
        servicos.TryAddSingleton<IPerfilAtual>(sp => sp.GetRequiredService<ServicoDePerfis>());
        servicos.TryAddSingleton<IRegrasDePerfil>(sp => sp.GetRequiredService<ServicoDePerfis>());
        servicos.TryAddSingleton<IResolvedorDeConflitos, ResolvedorQueAborta>();
        servicos.TryAddSingleton(sp => new ProtecaoDeBranches(sp.GetRequiredService<PastaDeDados>()));
        servicos.TryAddSingleton<IRegrasDeProtecao>(sp => sp.GetRequiredService<ProtecaoDeBranches>());
        servicos.TryAddSingleton<IValidadorDeCommit>(sp => sp.GetRequiredService<ProtecaoDeBranches>());
        servicos.AddSingleton<ICatalogoDeComandos>(sp => CatalogoDeComandos.Montar(sp.GetServices<IModulo>()));
        servicos.AddSingleton<IExecutorDeOperacoes>(MontarExecutor);
        return servicos.AddNucleoGit().AddOperacoesDeLote().AddFilaDeCherryPick();
    }

    /// <summary>Registra uma operação em lote e o módulo que expõe seus comandos.</summary>
    public static IServiceCollection AddModulo<TModulo>(this IServiceCollection servicos)
        where TModulo : class, IModulo =>
        servicos.AddSingleton<IModulo, TModulo>();

    static IServiceCollection AddNucleoGit(this IServiceCollection servicos) =>
        servicos
            .AddSingleton<ConsultasGit>()
            .AddSingleton<SugestoesDeBranches>()
            .AddSingleton<GuardaDePendencias>()
            .AddSingleton<LeitorDeEstado>()
            .AddSingleton<ILeitorDeSituacao, LeitorDeSituacao>()
            .AddSingleton<InformacoesDoAmbiente>()
            .AddSingleton<SaidaDeOperacoes>()
            .AddSingleton<CoordenadorDeOperacoes>()
            .AddSingleton<LeitorDeHistorico>()
            .AddSingleton<AutoStash>()
            .AddSingleton<PreparadorDeCherryPick>()
            .AddSingleton<AplicadorDeCommit>()
            .AddSingleton<ConflitoDeRebase>()
            .AddSingleton<FetchSilencioso>()
            .AddSingleton<FetchEmLote>()
            .AddSingleton<PullEmLote>()
            .AddSingleton<PullComRebaseEmLote>()
            .AddSingleton<SyncEmLote>()
            .AddSingleton<StatusEmLote>()
            .AddSingleton<CheckoutEmLote>()
            .AddSingleton<CriarBranchEmLote>()
            .AddSingleton<StashEmLote>()
            .AddSingleton<StashPopEmLote>()
            .AddSingleton<CherryPickEmLote>()
            .AddSingleton<RebaseEmLote>()
            .AddSingleton<ControlarRebase>()
            .AddSingleton<GitAvancado>()
            .AddSingleton<BuscarCommitEmLote>();

    // Ordem de fora para dentro: log, perfil, proteção, convenção de commit, execução.
    static IExecutorDeOperacoes MontarExecutor(IServiceProvider sp)
    {
        IExecutorDeOperacoes executor = new ExecutorDeOperacoes();
        executor = new ExecutorComConvencaoDeCommit(executor, sp.GetRequiredService<IValidadorDeCommit>());
        executor = new ExecutorComProtecao(executor, sp.GetRequiredService<IGit>(), sp.GetRequiredService<IRegrasDeProtecao>());
        executor = new ExecutorComPerfil(executor, sp.GetRequiredService<IPerfilAtual>(), sp.GetService<IRegrasDePerfil>());
        return new ExecutorComLog(executor, sp.GetRequiredService<ILoggerFactory>().CreateLogger<ExecutorComLog>());
    }
}
