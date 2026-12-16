namespace GitStation.Core.Interacao;

public enum DecisaoDeConflito { Continuar, Pular, Abortar, Pausar }

/// <summary>O que perguntar ao usuário quando uma operação para num conflito.</summary>
public sealed record ConflitoDoGit(
    string Operacao,
    Projeto Projeto,
    string Descricao,
    string Status,
    string? Aviso,
    string TextoContinuar,
    string TextoPular,
    string TextoAbortar,
    bool PermitePausar = false)
{
    /// <summary>Falso quando "pular" não tem sentido (um patch só, sem próximo passo): a tela esconde o botão.</summary>
    public bool PermitePular { get; init; } = true;
}

/// <summary>O Core para no conflito e pergunta; o App mostra a tela de decisão.</summary>
public interface IResolvedorDeConflitos
{
    Task<DecisaoDeConflito> DecidirAsync(ConflitoDoGit conflito, CancellationToken cancelar = default);
}

/// <summary>Sem tela para perguntar, o seguro é abortar: o repositório volta ao estado anterior.</summary>
public sealed class ResolvedorQueAborta : IResolvedorDeConflitos
{
    public Task<DecisaoDeConflito> DecidirAsync(ConflitoDoGit conflito, CancellationToken cancelar = default) =>
        Task.FromResult(DecisaoDeConflito.Abortar);
}
