using GitStation.Core.Diff;
using GitStation.Core.Interacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Mostra a decisão de conflito do merge e do rebase; sem resposta (janela fechada à força) aborta, o caminho seguro.</summary>
public sealed class ResolvedorDeConflitosWpf(IServicoDeJanelas janelas, ServicoDiff diff) : IResolvedorDeConflitos
{
    public const string JanelaId = "git.dialogo-conflito";

    internal sealed record Previa(ConflitoDoGit Conflito, IReadOnlyDictionary<(string Caminho, string Status), ContagemDeLinhas?> Linhas);

    public async Task<DecisaoDeConflito> DecidirAsync(ConflitoDoGit conflito, CancellationToken cancelar = default)
    {
        var arquivos = await diff.ListarLocaisAsync(conflito.Projeto.Caminho, EscopoDoDiff.Todas, incluirAssinaturas: false, cancelar);
        var linhas = arquivos.ValorOu([]).ToDictionary(a => (a.Caminho, a.CodigoStatus), a => a.Linhas);
        return await janelas.AbrirDialogoAsync(JanelaId, new Previa(conflito, linhas)) is DecisaoDeConflito decisao
            ? decisao : DecisaoDeConflito.Abortar;
    }
}
