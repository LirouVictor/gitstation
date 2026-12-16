namespace GitStation.Core.Diff;

public sealed partial class ServicoDiff
{
    /// <summary>Diff de dois conteúdos que não estão no repositório (a prévia de um patch), com as mesmas regras de binário, imagem e tamanho.</summary>
    public Task<Resultado<ModeloDiff>> CompararConteudoAsync(byte[]? antes, byte[]? depois, CancellationToken cancelar = default) =>
        MontarConteudoAsync(antes, depois, cancelar);
}
