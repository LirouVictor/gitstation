using System.Windows.Threading;

namespace GitStation.App.Modulos.CherryPick;

public partial class JanelaCherryPick
{
    bool _montando;

    /// <summary>
    /// Cada painel tem dois DataGrid (~90 ms de layout). O ativo entra no layout em curso; a grade de arquivos dele e os
    /// outros painéis visíveis entram depois, um por operação do Dispatcher, com teclado e mouse atendidos no intervalo.
    /// </summary>
    void MontarPaineis()
    {
        if (_modelo.PainelAtual is { } atual) atual.ConteudoMontado = true;
        if (IsLoaded && !_montando) MontarRestanteAsync().SemEsperar();
    }

    async Task MontarRestanteAsync()
    {
        _montando = true;
        try
        {
            while (true)
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (Fechando || !IsLoaded || ProximoAMontar() is not { } painel) return;
                if (painel.ConteudoMontado) painel.ArquivosMontados = true;
                else painel.ConteudoMontado = true;
                // Sem isto, na entrada animada o layout espera o quadro e vários painéis caem no mesmo.
                Paineis.UpdateLayout();
            }
        }
        finally
        {
            _montando = false;
        }
    }

    PainelDeHistorico? ProximoAMontar() =>
        _modelo.Paineis.Where(p => p.Visivel && !(p.ConteudoMontado && p.ArquivosMontados)).MaxBy(p => p == _modelo.PainelAtual);
}
