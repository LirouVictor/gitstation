using Microsoft.Extensions.DependencyInjection;

namespace GitStation.Core.CherryPick;

public static class CherryPickExtensions
{
    public const string ArquivoDaFila = "fila-cherry";

    /// <summary>Motor da fila de cherry-pick: armazenamento da fila, serviço, controle e a operação em lote.</summary>
    public static IServiceCollection AddFilaDeCherryPick(this IServiceCollection servicos) => servicos
        .AddSingleton<IArmazenamento<FilaDeCherryPick>>(sp => new Armazenamento<FilaDeCherryPick>(sp.GetRequiredService<PastaDeDados>(), ArquivoDaFila))
        .AddSingleton<ServicoDaFila>()
        .AddSingleton<PreparoDoProjeto>()
        .AddSingleton<AplicadorDaFila>()
        .AddSingleton<BackupsDaFila>()
        .AddSingleton<ControleDaFila>()
        .AddSingleton<LeitorDeDetalhes>()
        .AddSingleton<StashDeCommitsEmLote>()
        .AddSingleton<FilaDeCherryPickEmLote>();
}
