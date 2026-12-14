namespace GitStation.Core.Operacoes;

public abstract partial class OperacaoEmLote<TOpcoes, TResultado>
{
    // Até Paralelismo projetos ao mesmo tempo. Cada resultado fica na posição do projeto, então o resumo sai na ordem da
    // grade. Quem não chegou a começar (Parar, Cancelar ou um projeto que pediu para interromper o lote) vai para os não
    // executados; os que já rodavam terminam (Parar) ou têm o git encerrado pelo sinal Abortar (Cancelar).
    async Task<(List<ItemDoLote<TResultado>> Itens, IReadOnlyList<Projeto> NaoExecutados, bool Interrompido)> PercorrerEmParaleloAsync(
        IReadOnlyList<Projeto> alvo, TOpcoes opcoes, SinaisDoLote sinais)
    {
        var itens = new ItemDoLote<TResultado>?[alvo.Count];
        using var portao = new PortaoDeCredenciais();
        using var interromper = CancellationTokenSource.CreateLinkedTokenSource(sinais.PararApos, sinais.Abortar);
        var paralelo = new ParallelOptions { MaxDegreeOfParallelism = Paralelismo };
        await Parallel.ForEachAsync(Enumerable.Range(0, alvo.Count), paralelo, async (i, _) =>
        {
            if (interromper.IsCancellationRequested) return;
            // Desde a consulta do servidor: no log, tudo o que o git fez pelo projeto fica junto.
            using var bloco = progresso.AgruparProjeto(alvo[i].Nome);
            using var vez = await EsperarVezAsync(alvo[i], opcoes, portao, interromper.Token);
            if (vez is null || interromper.IsCancellationRequested) return;

            var item = await ExecutarComProgressoAsync(alvo[i], i + 1, alvo.Count, opcoes, sinais.Abortar);
            vez.Concluir(item.Resultado.Situacao != Situacao.Erro);
            itens[i] = item;
            if (item.Resultado.InterromperLote) interromper.Cancel();
        });

        var naoExecutados = alvo.Where((_, i) => itens[i] is null).ToArray();
        var feitos = itens.OfType<ItemDoLote<TResultado>>().ToList();
        return (feitos, naoExecutados, naoExecutados.Length > 0 || feitos.Exists(i => i.Resultado.Erro == Erro.Cancelado));
    }

    /// <summary>Nulo se o lote foi interrompido enquanto o projeto esperava a vez de pedir credencial.</summary>
    async Task<PortaoDeCredenciais.Passagem?> EsperarVezAsync(
        Projeto projeto, TOpcoes opcoes, PortaoDeCredenciais portao, CancellationToken interromper)
    {
        try
        {
            IReadOnlyList<string> servidores;
            try
            {
                servidores = await ServidoresAsync(projeto, opcoes, interromper);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                servidores = ["?"]; // sem saber o servidor, conta como um ainda não liberado: roda sozinho
            }
            return await portao.EntrarAsync(servidores, interromper);
        }
        catch (OperationCanceledException) when (interromper.IsCancellationRequested)
        {
            return null;
        }
    }
}
