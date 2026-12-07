using GitStation.Core.Protecao;

namespace GitStation.Core.Operacoes.Decoradores;

/// <summary>Opções de uma operação que cria commit; a convenção da equipe é conferida antes de executar.</summary>
public interface IComMensagemDeCommit
{
    string MensagemDeCommit { get; }
}

/// <summary>Recusa a operação quando a mensagem de commit não segue a convenção.</summary>
public sealed class ExecutorComConvencaoDeCommit(IExecutorDeOperacoes interno, IValidadorDeCommit validador) : IExecutorDeOperacoes
{
    public Task<Resultado<ResumoDoLote<TResultado>>> ExecutarAsync<TOpcoes, TResultado>(
        OperacaoEmLote<TOpcoes, TResultado> operacao, TOpcoes opcoes, SinaisDoLote sinais = default)
    {
        if (opcoes is IComMensagemDeCommit comMensagem && validador.Validar(comMensagem.MensagemDeCommit) is { } motivo)
            return Task.FromResult(Resultado.Falha<ResumoDoLote<TResultado>>(new Erro(Mensagens.Ler("ConvencaoFora"), motivo, Mensagens.Ler("ConvencaoAjuste"))));

        return interno.ExecutarAsync(operacao, opcoes, sinais);
    }
}
