using System.Windows.Threading;
using GitStation.Core.Atualizacao;

namespace GitStation.App.Modulos.Instalacoes;

internal sealed class VerificacaoAutomatica : IDisposable
{
    readonly ServicoDeInstalacoes _servico;
    readonly Action<string> _avisar;
    readonly DispatcherTimer _relogio;
    CancellationTokenSource? _consulta;

    public VerificacaoAutomatica(ServicoDeInstalacoes servico, Dispatcher dispatcher, Action<string> avisar)
    {
        (_servico, _avisar) = (servico, avisar);
        _relogio = new(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromHours(6) };
        _relogio.Tick += AoDisparar;
        _servico.VerificacaoAutomaticaMudou += AoMudarPreferencia;
        AoMudarPreferencia(this, EventArgs.Empty);
    }

    void AoMudarPreferencia(object? remetente, EventArgs argumentos)
    {
        if (!_servico.VerificarAutomaticamente)
        {
            Parar();
            return;
        }

        _relogio.Start();
        _ = _relogio.Dispatcher.InvokeAsync(AoDisparar, DispatcherPriority.Background);
    }

    void AoDisparar(object? remetente, EventArgs argumentos) => ConsultarAsync().SemEsperar();

    void AoDisparar() => ConsultarAsync().SemEsperar();

    async Task ConsultarAsync()
    {
        if (!_relogio.IsEnabled || _consulta is not null || !_servico.Situacao.Instalado) return;
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        _consulta = prazo;
        try
        {
            var resultado = await _servico.VerificarAsync(prazo.Token);
            if (!prazo.IsCancellationRequested && resultado is { Estado: EstadoDaVerificacao.NovaVersao, Versao: { } versao })
                _avisar(versao);
        }
        finally
        {
            if (_consulta == prazo) _consulta = null;
        }
    }

    void Parar()
    {
        _relogio.Stop();
        _consulta?.Cancel();
        _consulta = null;
    }

    public void Dispose()
    {
        _servico.VerificacaoAutomaticaMudou -= AoMudarPreferencia;
        _relogio.Tick -= AoDisparar;
        Parar();
    }
}
