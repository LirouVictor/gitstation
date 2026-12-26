using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core.Estado;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Leitura da situação em pequenos lotes: cada projeto lido entra na grade sem esperar o mais lento. O resultado completo ainda é
/// aplicado no fim, como antes, então o estado final não depende de quantos lotes chegaram.
/// </summary>
public sealed partial class GradeDeProjetosViewModel
{
    /// <summary>Um lote da leitura em curso mudou linhas da grade: a saúde dos grupos acompanha. A <see cref="Lida"/> continua vindo uma vez, no fim.</summary>
    public event Action? LoteLido;

    /// <summary>F5 ou botão Atualizar: lê de novo, mesmo dentro do intervalo.</summary>
    [RelayCommand]
    public Task AtualizarAsync()
    {
        foreach (var item in _todos) item.PullRequestConsultadoEm = default;
        return LerAsync();
    }

    /// <summary>Janela voltou ao foco: só lê se passou o intervalo e não há operação nem leitura em curso.</summary>
    public Task AtualizarAoFocarAsync() =>
        _relogio.GetUtcNow() - _ultimaLeitura < IntervaloEntreLeituras ? Task.CompletedTask : LerAsync();

    /// <summary>Lê o estado de todos os projetos. Não faz nada durante uma operação (ela mesma pede a leitura ao terminar).</summary>
    public async Task LerAsync(IReadOnlyList<Projeto>? prioritarios = null)
    {
        if (_coordenador.EmAndamento || _encerrar.IsCancellationRequested) return;
        if (Lendo)
        {
            if (prioritarios is not null) _reler = true;
            return;
        }
        Lendo = true;
        try
        {
            await ReleWorktreesAsync();
            if (_coordenador.EmAndamento) return;
            var todos = _todos.Select(i => i.Projeto).ToArray();
            if (prioritarios is { Count: > 0 })
            {
                var caminhos = prioritarios.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
                await LerProjetosAsync([.. todos.Where(p => caminhos.Contains(p.Caminho))]);
                todos = [.. todos.Where(p => !caminhos.Contains(p.Caminho))];
            }
            await LerProjetosAsync(todos);
            _ultimaLeitura = _relogio.GetUtcNow();
            Lida?.Invoke();
            LerPullRequestsAsync().SemEsperar();
        }
        catch (OperationCanceledException) when (_encerrar.IsCancellationRequested)
        {
            // App fechando: a leitura foi interrompida de propósito.
        }
        finally
        {
            Lendo = false;
            if (_reler && !_encerrar.IsCancellationRequested)
            {
                _reler = false;
                LerAsync().SemEsperar();
            }
        }
    }

    // Worktree criada ou removida (pelo app ou fora dele): o registro do git é relido sem processo e fora da UI. Se mudou, a
    // grade se refaz (AoAlterarProjetos) antes de a leitura começar, então esta mesma leitura já cobre as linhas novas.
    async Task ReleWorktreesAsync()
    {
        _descobrindo = true;
        try
        {
            await _configuracao.ReleWorktreesAsync(_encerrar.Token);
        }
        finally
        {
            _descobrindo = false;
        }
    }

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
        var mudou = AplicarSituacoes(lidas);
        AtualizarLinhasLidas();
        // Os últimos projetos podem chegar só no resultado final: a saúde dos grupos não espera os últimos commits.
        if (mudou) LoteLido?.Invoke();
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
        if (_encerrar.IsCancellationRequested || !AplicarSituacoes(lote)) return;
        AtualizarLinhasLidas();
        LoteLido?.Invoke();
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
