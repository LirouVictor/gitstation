using GitStation.Core.Configuracoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Quando roda o próximo fetch automático. O intervalo vem de Configurações &gt; Git; ao mudar, a contagem recomeça a partir
/// do momento da mudança (sem reiniciar o app). O disparo chega pelo <paramref name="disparar"/>, na thread do temporizador.
/// </summary>
public sealed class AgendaDoFetch(TimeProvider relogio, Action disparar) : IDisposable
{
    ITimer? _temporizador;

    public TimeSpan Intervalo { get; private set; } = IntervaloDe(new ConfiguracoesGerais());

    /// <summary>Próximo disparo; nulo com o fetch automático desligado.</summary>
    public DateTimeOffset? Proximo { get; private set; }

    public static TimeSpan IntervaloDe(ConfiguracoesGerais configuracoes) =>
        TimeSpan.FromMinutes(Math.Clamp(configuracoes.Git.FetchMinutos, 1, 240));

    /// <summary>Liga, desliga ou reagenda: o próximo disparo fica a um <paramref name="intervalo"/> de agora.</summary>
    public void Configurar(bool ligado, TimeSpan intervalo)
    {
        _temporizador?.Dispose();
        _temporizador = null;
        Intervalo = intervalo;
        Proximo = ligado ? relogio.GetUtcNow() + intervalo : null;
        if (ligado) _temporizador = relogio.CreateTimer(_ => disparar(), null, intervalo, intervalo);
    }

    /// <summary>O temporizador disparou: a contagem do próximo começa agora.</summary>
    public void Avancar()
    {
        if (Proximo is not null) Proximo = relogio.GetUtcNow() + Intervalo;
    }

    public void Dispose()
    {
        _temporizador?.Dispose();
        _temporizador = null;
    }
}
