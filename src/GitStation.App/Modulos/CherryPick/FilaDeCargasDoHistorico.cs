namespace GitStation.App.Modulos.CherryPick;

// Usada pelo Dispatcher da janela: a aba ativa pode mudar enquanto os pedidos aguardam.
sealed class FilaDeCargasDoHistorico(Func<PainelDeHistorico?> painelAtual)
{
    readonly int _limite = 2;
    readonly List<Carga> _pendentes = [];
    readonly HashSet<PainelDeHistorico> _ativos = [];
    bool _despachando;

    sealed record Carga(PainelDeHistorico Painel, Func<bool, Task> Ler, bool Atualizar, TaskCompletionSource Fim);

    public bool EmCurso(PainelDeHistorico painel) => _ativos.Contains(painel);

    public Task AgendarAsync(PainelDeHistorico painel, Func<bool, Task> ler, bool atualizar = false)
    {
        if (_ativos.Contains(painel)) painel.CancelarLeitura(atualizar);
        var indice = _pendentes.FindIndex(carga => carga.Painel == painel);
        if (indice >= 0)
        {
            var anterior = _pendentes[indice];
            _pendentes[indice] = anterior with { Ler = ler, Atualizar = anterior.Atualizar || atualizar };
            return anterior.Fim.Task;
        }

        var fim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendentes.Add(new(painel, ler, atualizar, fim));
        Despachar();
        return fim.Task;
    }

    public Task AgendarPaginaAsync(PainelDeHistorico painel) =>
        !painel.PodeCarregarMais || _ativos.Contains(painel) || _pendentes.Exists(carga => carga.Painel == painel)
            ? Task.CompletedTask : AgendarAsync(painel, _ => painel.CarregarMaisAsync());

    public void CancelarPendentes()
    {
        foreach (var carga in _pendentes) carga.Fim.SetResult();
        _pendentes.Clear();
    }

    void Despachar()
    {
        if (_despachando) return;
        _despachando = true;
        try
        {
            while (_ativos.Count < _limite && _pendentes.Count > 0)
            {
                var atual = painelAtual();
                var indice = _pendentes.FindIndex(carga => carga.Painel == atual && !_ativos.Contains(carga.Painel));
                if (indice < 0) indice = _pendentes.FindIndex(carga => !_ativos.Contains(carga.Painel));
                if (indice < 0) break;
                var carga = _pendentes[indice];
                _pendentes.RemoveAt(indice);
                _ativos.Add(carga.Painel);
                _ = ExecutarAsync(carga);
            }
        }
        finally
        {
            _despachando = false;
        }
    }

    async Task ExecutarAsync(Carga carga)
    {
        try
        {
            await carga.Ler(carga.Atualizar);
            carga.Fim.SetResult();
        }
        catch (Exception erro)
        {
            carga.Fim.SetException(erro);
        }
        finally
        {
            _ativos.Remove(carga.Painel);
            Despachar();
        }
    }
}
