using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// O editor não devolveu o texto pedido: caiu, a janela fechou ou o prazo venceu (<see cref="SemResposta"/>, renderizador
/// vivo e travado). Em todos os casos nada foi gravado.
/// </summary>
internal sealed class EditorParouException(bool semResposta = false)
    : InvalidOperationException(Textos.Ler(semResposta ? "EditorSemRespostaSemGravar" : "EditorParouSemGravar"))
{
    internal bool SemResposta { get; } = semResposta;
}