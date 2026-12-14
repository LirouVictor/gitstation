namespace GitStation.Core.Operacoes;

/// <summary>Identificação de uma operação e se ela é destrutiva, lidas pelos decoradores (log, proteção).</summary>
public interface IOperacaoEmLote
{
    string Id { get; }

    string Nome { get; }

    /// <summary>Reescreve histórico ou publica: sujeita à proteção de branches.</summary>
    bool Destrutiva { get; }
}

/// <summary>
/// Fluxo único das operações em lote: validar, prévia, confirmar, executar por projeto (com progresso e
/// "parar após o atual") e resumo. Cada operação implementa só <see cref="ExecutarEmProjeto"/>.
/// </summary>
public abstract partial class OperacaoEmLote<TOpcoes, TResultado>(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso) : IOperacaoEmLote
{
    /// <summary>Todos os projetos conhecidos, para operações que não usam só os marcados (ex.: "mudar a branch de TODOS").</summary>
    protected IProjetos ProjetosConhecidos => projetos;

    /// <summary>Para perguntas no meio da execução (uma tag que diverge do origin, por exemplo).</summary>
    protected IServicoDeDialogos Dialogos => dialogos;

    public abstract string Id { get; }

    public abstract string Nome { get; }

    public virtual bool Destrutiva => false;

    /// <summary>
    /// Quantos projetos rodam ao mesmo tempo; 1 (padrão) é em série. Só para operações que não perguntam nada no meio
    /// do projeto (diálogo de conflito, por exemplo): a ordem do resumo continua a dos projetos.
    /// </summary>
    public virtual int Paralelismo => 1;

    /// <summary>Servidores que o projeto vai contatar; no lote em paralelo, só um projeto por vez pode pedir credencial a um servidor ainda não liberado.</summary>
    protected virtual Task<IReadOnlyList<string>> ServidoresAsync(Projeto projeto, TOpcoes opcoes, CancellationToken cancelar) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Projetos que a operação vai percorrer; por padrão, os marcados na grade.</summary>
    public virtual IReadOnlyList<Projeto> ProjetosAlvo(TOpcoes opcoes) => projetos.Marcados;

    /// <summary>Erro que impede a execução (nenhum projeto, opção inválida…) ou nulo.</summary>
    protected virtual Erro? Validar(TOpcoes opcoes, IReadOnlyList<Projeto> alvo) =>
        alvo.Count == 0 ? new Erro(Mensagens.Ler("NenhumProjetoMarcado"), null, Mensagens.Ler("MarqueUmProjeto")) : null;

    /// <summary>Como <see cref="Validar"/>, para validações que precisam do git (nome de branch, por exemplo).</summary>
    protected virtual Task<Erro?> ValidarAsync(TOpcoes opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult(Validar(opcoes, alvo));

    /// <summary>Congela o plano da chamada antes de pedir confirmação.</summary>
    protected virtual Task<TOpcoes> PrepararOpcoesAsync(TOpcoes opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult(opcoes);

    /// <summary>Prévia a confirmar; nulo significa executar direto (operações só de leitura).</summary>
    protected virtual Task<Previa?> MontarPreviaAsync(TOpcoes opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(null);

    protected abstract Task<ResultadoDoProjeto<TResultado>> ExecutarEmProjeto(Projeto projeto, TOpcoes opcoes, CancellationToken cancelar);

    /// <summary>Passo depois do último projeto (itens extras e observações do resumo); roda também se o lote parou.</summary>
    protected virtual Task<ConclusaoDoLote<TResultado>> ConcluirAsync(
        TOpcoes opcoes, IReadOnlyList<ItemDoLote<TResultado>> itens, bool interrompido, CancellationToken cancelar) =>
        Task.FromResult(new ConclusaoDoLote<TResultado>());

    public async Task<Resultado<ResumoDoLote<TResultado>>> ExecutarAsync(TOpcoes opcoes, SinaisDoLote sinais = default)
    {
        var alvo = ProjetosAlvo(opcoes);
        if (await ValidarAsync(opcoes, alvo, sinais.Abortar) is { } invalido) return Resultado.Falha<ResumoDoLote<TResultado>>(invalido);

        opcoes = await PrepararOpcoesAsync(opcoes, alvo, sinais.Abortar);
        var previa = await MontarPreviaAsync(opcoes, alvo, sinais.Abortar);
        if (previa is not null && Destrutiva) previa = previa with { Destrutiva = true };
        if (previa is not null && !await dialogos.ConfirmarAsync(previa))
            return Resultado.Falha<ResumoDoLote<TResultado>>(Erro.Cancelado);

        var (itens, naoExecutados, interrompido) = await PercorrerAsync(alvo, opcoes, sinais);
        var conclusao = await ConcluirSemExcecaoAsync(opcoes, itens, interrompido, sinais.Abortar);
        var resumo = new ResumoDoLote<TResultado>(Nome, [.. itens, .. conclusao.Itens], interrompido)
        {
            NaoExecutados = [.. naoExecutados.Select(p => p.Nome)],
            LinhasNaoExecutadas = [.. naoExecutados.Select(p => new LinhaDoResumo(p.Nome, Situacao.Aviso, "") { Caminho = p.Caminho })],
            CaminhosParaRetomar = [.. itens.Concat(conclusao.Itens).Where(i => i.Resultado.Situacao == Situacao.Erro)
                .Select(i => i.Projeto.Caminho).Concat(naoExecutados.Select(p => p.Caminho)).Distinct(StringComparer.OrdinalIgnoreCase)],
            Observacoes = conclusao.Observacoes,
        };
        await dialogos.MostrarResumoAsync(resumo);
        return Resultado.Ok(resumo);
    }

    async Task<(List<ItemDoLote<TResultado>> Itens, IReadOnlyList<Projeto> NaoExecutados, bool Interrompido)> PercorrerAsync(
        IReadOnlyList<Projeto> alvo, TOpcoes opcoes, SinaisDoLote sinais)
    {
        if (Paralelismo > 1 && alvo.Count > 1) return await PercorrerEmParaleloAsync(alvo, opcoes, sinais);

        var itens = new List<ItemDoLote<TResultado>>();
        var interrompido = false;
        for (var i = 0; i < alvo.Count; i++)
        {
            if (sinais.PararApos.IsCancellationRequested || sinais.Abortar.IsCancellationRequested)
                return (itens, alvo.Skip(i).ToArray(), true);

            var item = await ExecutarComProgressoAsync(alvo[i], i + 1, alvo.Count, opcoes, sinais.Abortar);
            itens.Add(item);
            if (item.Resultado.InterromperLote) return (itens, alvo.Skip(i + 1).ToArray(), true);
            if (item.Resultado.Erro == Erro.Cancelado) interrompido = true;
        }

        return (itens, [], interrompido);
    }

    async Task<ConclusaoDoLote<TResultado>> ConcluirSemExcecaoAsync(
        TOpcoes opcoes, IReadOnlyList<ItemDoLote<TResultado>> itens, bool interrompido, CancellationToken cancelar)
    {
        try
        {
            return await ConcluirAsync(opcoes, itens, interrompido, cancelar);
        }
        catch (Exception ex)
        {
            return new ConclusaoDoLote<TResultado>
            {
                Observacoes = [new ObservacaoDoLote(Mensagens.Formatar("FalhaAoConcluirLote", ex.Message), Situacao.Erro)],
            };
        }
    }

    async Task<ItemDoLote<TResultado>> ExecutarComProgressoAsync(Projeto projeto, int indice, int total, TOpcoes opcoes, CancellationToken abortar)
    {
        progresso.Relatar(new(FaseDoProjeto.Iniciou, indice, total, projeto.Nome));
        var resultado = await ExecutarSemExcecaoAsync(projeto, opcoes, abortar);
        progresso.Relatar(new(FaseDoProjeto.Terminou, indice, total, projeto.Nome, resultado.Situacao, resultado.Mensagem));
        return new ItemDoLote<TResultado>(projeto, resultado);
    }

    // Exceção em um projeto vira erro daquele projeto; os demais continuam.
    async Task<ResultadoDoProjeto<TResultado>> ExecutarSemExcecaoAsync(Projeto projeto, TOpcoes opcoes, CancellationToken abortar)
    {
        try
        {
            return await ExecutarEmProjeto(projeto, opcoes, abortar);
        }
        catch (OperationCanceledException) when (abortar.IsCancellationRequested)
        {
            return ResultadoDoProjeto<TResultado>.Falha(Erro.Cancelado);
        }
        catch (Exception ex)
        {
            return ResultadoDoProjeto<TResultado>.Falha(new Erro(Mensagens.Ler("FalhaInesperada"), ex.Message));
        }
    }
}
