using System.Windows.Threading;
using GitStation.Core.Estado;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Leitura da situação em pequenos lotes: cada projeto lido entra na grade sem esperar o mais lento. O resultado completo ainda é
/// aplicado no fim, como antes, então o estado final não depende de quantos lotes chegaram.
/// </summary>
public sealed partial class GradeDeProjetosViewModel
{
    async Task LerProjetosAsync(Projeto[] projetos)
    {
        if (projetos.Length == 0) return;
        var anteriores = new Dictionary<string, SituacaoDoProjeto>(_lidas, StringComparer.OrdinalIgnoreCase);
        var lotes = new LidosEmLotes(this);
        IReadOnlyList<SituacaoDoProjeto> lidas;
        try
        {
            lidas = await _leitor.LerTodosAsync(projetos, anteriores, lotes, _encerrar.Token);
        }
        finally
        {
            lotes.Encerrar();
        }
        AplicarSituacoes(lidas);
        AtualizarLinhasLidas();
        await LerUltimosCommitsAsync(projetos);
    }

    /// <returns>Se alguma linha mudou.</returns>
    bool AplicarSituacoes(IEnumerable<SituacaoDoProjeto> lidas)
    {
        var atuais = lidas.ToDictionary(s => s.Projeto.Caminho, StringComparer.OrdinalIgnoreCase);
        var mudou = false;
        foreach (var item in _todos)
            if (atuais.TryGetValue(item.Caminho, out var lida) && lida.Projeto.FonteDaVersao == item.Projeto.FonteDaVersao)
            {
                _lidas[item.Caminho] = lida;
                mudou |= !EqualityComparer<SituacaoDoProjeto?>.Default.Equals(item.Situacao, lida);
                item.Situacao = lida;
            }
        return mudou;
    }

    /// <summary>Com busca, a linha pode passar a casar (branch, versão); sem ela, só as contagens dos grupos mudam.</summary>
    void AtualizarLinhasLidas()
    {
        if (!string.IsNullOrWhiteSpace(Busca)) Filtrar();
        else ContarGrupos();
    }

    void PublicarLote(IReadOnlyList<SituacaoDoProjeto> lote)
    {
        if (!_encerrar.IsCancellationRequested && AplicarSituacoes(lote)) AtualizarLinhasLidas();
    }

    /// <summary>
    /// Junta os projetos que o leitor avisa (de qualquer thread) e publica no dispatcher de quem leu, com prioridade de fundo: entrada
    /// e desenho passam na frente e os avisos que chegam enquanto isso saem no mesmo lote. Fora de um dispatcher (testes sem tela),
    /// não publica nada antes do fim. Encerrado no fim da leitura, por erro ou cancelamento: um lote atrasado não chega depois.
    /// </summary>
    sealed class LidosEmLotes(GradeDeProjetosViewModel grade) : IProgress<SituacaoDoProjeto>
    {
        readonly Dispatcher? _dispatcher = SynchronizationContext.Current is DispatcherSynchronizationContext ? Dispatcher.CurrentDispatcher : null;
        readonly object _trava = new();
        List<SituacaoDoProjeto> _pendentes = [];
        bool _encerrado;

        public void Report(SituacaoDoProjeto value)
        {
            if (_dispatcher is null) return;
            lock (_trava)
            {
                if (_encerrado) return;
                _pendentes.Add(value);
                if (_pendentes.Count > 1) return;
            }
            _dispatcher.InvokeAsync(Publicar, DispatcherPriority.Background);
        }

        public void Encerrar()
        {
            lock (_trava) _encerrado = true;
        }

        void Publicar()
        {
            List<SituacaoDoProjeto> lote;
            lock (_trava)
            {
                if (_encerrado) return;
                (lote, _pendentes) = (_pendentes, []);
            }
            grade.PublicarLote(lote);
        }
    }
}
