using GitStation.App.Localizacao;
using GitStation.Core.Estado;
using GitStation.Core.Historico;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Uma linha do cartão "Stashes" da lateral: o projeto, quantos stashes e a idade do mais antigo.</summary>
public sealed class StashDaLateral(Projeto projeto, StashesDoProjeto stashes, DateTimeOffset agora)
{
    public Projeto Projeto { get; } = projeto;

    public string Nome => Projeto.Nome;

    public int Quantidade { get; } = stashes.Quantidade;

    /// <summary>"3 · há 12 dias"; sem data no reflog, só a quantidade.</summary>
    public string Texto { get; } = stashes.MaisAntigo == DateTimeOffset.MinValue
        ? stashes.Quantidade.ToString(System.Globalization.CultureInfo.CurrentCulture)
        : Textos.Formatar("StashesQuantidadeEIdade", stashes.Quantidade, DataRelativa.Texto(stashes.MaisAntigo, agora));

    public string Dica { get; } = stashes.MaisAntigo == DateTimeOffset.MinValue
        ? Textos.Formatar("StashesDicaSemData", stashes.Quantidade)
        : Textos.Formatar("StashesDica", stashes.Quantidade, stashes.MaisAntigo.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture));
}
