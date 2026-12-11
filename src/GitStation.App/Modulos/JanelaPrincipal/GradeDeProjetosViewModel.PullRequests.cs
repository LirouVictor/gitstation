using System.Windows.Threading;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed partial class GradeDeProjetosViewModel
{
    static readonly TimeSpan ValidadeDosPullRequests = TimeSpan.FromMinutes(2);
    readonly LeitorDePullRequest? _leitorDePullRequests;
    bool _lendoPullRequests;
    bool _relerPullRequests;

    async Task LerPullRequestsAsync()
    {
        if (_leitorDePullRequests is not { } leitor || _encerrar.IsCancellationRequested) return;
        if (_lendoPullRequests)
        {
            _relerPullRequests = true;
            return;
        }

        var agora = _relogio.GetUtcNow();
        var alvos = _todos.Where(i => i.ChaveDoPullRequest is not null && agora - i.PullRequestConsultadoEm >= ValidadeDosPullRequests)
            .Select(i => (Item: i, Chave: i.ChaveDoPullRequest!.Value)).ToArray();
        if (alvos.Length == 0) return;

        _lendoPullRequests = true;
        var dispatcher = Dispatcher.CurrentDispatcher;
        try
        {
            await Parallel.ForEachAsync(alvos, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = _encerrar.Token },
                async (alvo, cancelar) =>
                {
                    var resultado = await leitor.LerAsync(alvo.Item.Caminho, alvo.Chave.Branch, cancelar);
                    await dispatcher.InvokeAsync(() =>
                    {
                        if (alvo.Item.ChaveDoPullRequest != alvo.Chave) return;
                        alvo.Item.ConsultaDePullRequest = resultado;
                        alvo.Item.PullRequestConsultadoEm = _relogio.GetUtcNow();
                    }, DispatcherPriority.Background, cancelar);
                });
        }
        catch (OperationCanceledException) when (_encerrar.IsCancellationRequested) { }
        finally
        {
            _lendoPullRequests = false;
            if (_relerPullRequests)
            {
                _relerPullRequests = false;
                LerPullRequestsAsync().SemEsperar();
            }
        }
    }
}
