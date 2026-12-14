using System.Runtime;

namespace GitStation.App.Inicializacao;

/// <summary>
/// Devolve ao Windows a memória das janelas fechadas. Com o app parado, o .NET não faz coleta completa sozinho: depois de
/// fechar o histórico de 27 mil commits, 50 a 80 MB de objetos mortos seguiam no heap e a memória comprometida não voltava
/// (medido em 2026-12-11; nenhuma referência ficava viva). Alguns segundos depois do último fechamento, uma coleta completa
/// e compactada, com o heap de objetos grandes, roda uma vez. Ela pausa o app por 25 a 45 ms, então só roda quando o heap
/// cresceu ao menos <see cref="SobraMinima"/> desde a última.
/// </summary>
internal static class DevolucaoDeMemoria
{
    const long MiB = 1024 * 1024;
    internal const long SobraMinima = 24 * MiB;
    internal static readonly TimeSpan Atraso = TimeSpan.FromSeconds(3);

    static readonly object _trava = new();
    static System.Threading.Timer? _relogio;
    static long _depoisDaUltima = 16 * MiB;

    /// <summary>Agenda a coleta para daqui a <see cref="Atraso"/>; outro fechamento nesse intervalo adia para depois dele.</summary>
    public static void AgendarAposFechar()
    {
        lock (_trava)
        {
            _relogio ??= new System.Threading.Timer(_ => Coletar());
            _relogio.Change(Atraso, Timeout.InfiniteTimeSpan);
        }
    }

    /// <param name="alocado">Bytes no heap agora, mortos inclusive (<c>GC.GetTotalMemory(false)</c>).</param>
    /// <param name="comprometido">Memória que o GC tinha comprometida na última coleta.</param>
    /// <param name="depoisDaUltima">O maior dos dois logo depois da última coleta feita aqui.</param>
    internal static bool Vale(long alocado, long comprometido, long depoisDaUltima) =>
        Math.Max(alocado, comprometido) - depoisDaUltima >= SobraMinima;

    static void Coletar()
    {
        if (!Vale(GC.GetTotalMemory(false), GC.GetGCMemoryInfo().TotalCommittedBytes, Interlocked.Read(ref _depoisDaUltima)))
            return;
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        Interlocked.Exchange(ref _depoisDaUltima, Math.Max(GC.GetTotalMemory(false), GC.GetGCMemoryInfo().TotalCommittedBytes));
    }
}
