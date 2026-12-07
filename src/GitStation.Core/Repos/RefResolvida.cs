namespace GitStation.Core.Repos;

public enum TipoDeRef { BranchLocal, BranchEmOrigin, Tag }

/// <param name="Ref">O que passar ao git.</param>
public sealed record RefResolvida(string Ref, TipoDeRef Tipo)
{
    public string Descricao => Tipo switch
    {
        TipoDeRef.BranchLocal => Mensagens.Ler("RefBranchLocal"),
        TipoDeRef.BranchEmOrigin => Mensagens.Ler("RefBranchEmOrigin"),
        _ => "tag",
    };
}
