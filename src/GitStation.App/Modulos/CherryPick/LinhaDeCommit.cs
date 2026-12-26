using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Localizacao;
using GitStation.Core.Historico;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Uma linha da grade. A marcação vive no painel (por hash) para sobreviver a filtros e recargas.</summary>
public sealed partial class LinhaDeCommit(CommitLinha commit, int indice, bool marcado) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDasBranches), nameof(DicaDasBranches))]
    MapaBranches? _mapa;

    [ObservableProperty]
    bool _marcado = marcado;

    public CommitLinha Commit { get; } = commit;

    public LinhaDoGrafo? Grafo { get; set; }

    public int Indice { get; } = indice;

    public string Curto => Commit.Curto;

    public string Autor => Commit.Autor;

    public DateTime Data => Commit.Data;

    public string Assunto => Commit.Assunto;

    public string Refs => Commit.Refs;

    /// <summary>Branch da ponta → pasta, para as branches deste commit que estão abertas em outra worktree.</summary>
    public IReadOnlyDictionary<string, string> AbertasEmOutraPasta { get; init; } = new Dictionary<string, string>();

    IEnumerable<string> BranchesNaPonta => Commit.Refs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(r => r.StartsWith("HEAD -> ", StringComparison.Ordinal) ? r[8..] : r)
        .Where(AbertasEmOutraPasta.ContainsKey);

    public bool TemWorktree => AbertasEmOutraPasta.Count > 0 && BranchesNaPonta.Any();

    public string DicaDaWorktree => string.Join(Environment.NewLine,
        BranchesNaPonta.Select(b => Textos.Formatar("WorktreeHistoricoAbertaEm", b, AbertasEmOutraPasta[b])));

    public string ResumoDasBranches
    {
        get
        {
            if (Mapa is null) return "—";
            var nomes = Mapa.De(Commit.Hash);
            return nomes.Count == 0 ? Textos.Ler("SemBranch") : LeitorDeHistorico.ResumoBranches(nomes);
        }
    }

    public string DicaDasBranches => Mapa is null ? Textos.Ler("BranchesIndisponiveis") :
        string.Join(Environment.NewLine, Mapa.De(Commit.Hash));

    public bool EhMerge => Commit.Merge;

    internal Action<LinhaDeCommit>? AoMarcar { get; set; }

    partial void OnMarcadoChanged(bool value) => AoMarcar?.Invoke(this);
}
