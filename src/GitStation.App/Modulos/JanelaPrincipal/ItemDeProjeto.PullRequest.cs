using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Localizacao;
using GitStation.Core.Repos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed partial class ItemDeProjeto
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PullRequestTexto), nameof(PullRequestDica), nameof(TemPullRequest))]
    ConsultaDePullRequest? _consultaDePullRequest;

    internal DateTimeOffset PullRequestConsultadoEm { get; set; }

    internal (string Branch, string Upstream)? ChaveDoPullRequest => ChaveDe(Situacao);

    public bool TemPullRequest => ConsultaDePullRequest?.PullRequest is not null;

    public string PullRequestTexto => ConsultaDePullRequest?.PullRequest is { } pr
        ? $"#{pr.Numero} · {Textos.Ler(pr.Rascunho ? "PullRequestRascunho" : $"PullRequestChecks{pr.Checks}")}"
        : ConsultaDePullRequest?.Indisponivel == true ? Textos.Ler("PullRequestIndisponivel") : "—";

    public string PullRequestDica => ConsultaDePullRequest?.PullRequest is { } pr
        ? $"{PullRequestTexto} · {Textos.Ler(pr.Revisao switch
        {
            "APPROVED" => "PullRequestAprovado",
            "CHANGES_REQUESTED" => "PullRequestMudancasPedidas",
            "REVIEW_REQUIRED" => "PullRequestRevisaoPendente",
            _ => "PullRequestSemRevisao",
        })}"
        : ConsultaDePullRequest?.Indisponivel == true ? Textos.Ler("PullRequestDicaIndisponivel") : Textos.Ler("PullRequestSemDados");

    static (string Branch, string Upstream)? ChaveDe(Core.Estado.SituacaoDoProjeto? situacao) =>
        situacao?.Estado is { Detached: false, TemUpstream: true, Branch.Length: > 0, Falha.Length: 0 } estado
            ? (estado.Branch, estado.Upstream) : null;
}
