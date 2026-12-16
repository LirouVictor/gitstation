using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.Core.Estado;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Cartões da barra lateral: grupos (marcação em bloco), estado recolhido.</summary>
public sealed partial class BarraLateralViewModel : ObservableObject, IDisposable
{
    static readonly TomDeCor[] _tonsDosGruposPersonalizados =
        [TomDeCor.GrupoWeb, TomDeCor.Roxo, TomDeCor.GrupoApp, TomDeCor.Amarelo, TomDeCor.Vermelho];

    readonly IProjetos _projetos;
    readonly IConfiguracaoDeProjetos _configuracao;
    readonly PreferenciasDaJanelaServico _preferencias;
    IReadOnlyDictionary<string, SaudeDoProjeto> _saude = new Dictionary<string, SaudeDoProjeto>();

    [ObservableProperty]
    bool _recolhida;

    /// <summary>Modelo B da barra (painel contínuo, sem molduras): a tela troca o estilo dos blocos por este valor.</summary>
    [ObservableProperty]
    bool _modeloB;

    /// <summary>Modelo C (compacto) e D (cartões grandes com borda de destaque).</summary>
    [ObservableProperty]
    bool _modeloC;

    [ObservableProperty]
    bool _modeloD;

    public BarraLateralViewModel(
        IProjetos projetos, IConfiguracaoDeProjetos configuracao, PreferenciasDaJanelaServico preferencias,
        IPreferenciasDeAparencia aparencia)
    {
        (_projetos, _configuracao, _preferencias) = (projetos, configuracao, preferencias);
        _recolhida = preferencias.Valor.BarraRecolhida;
        _esquecidosRecolhidos = preferencias.Valor.EsquecidosRecolhidos;
        (_modeloB, _modeloC, _modeloD) = Modelos(aparencia.Valor.Barra);
        aparencia.Alterado += p => (ModeloB, ModeloC, ModeloD) = Modelos(p.Barra);
        Reconstruir();
        _projetos.Alterado += AoAlterarProjetos;
        _configuracao.Alterado += AoAlterarProjetos;
    }


    public ObservableCollection<ItemDeGrupo> Grupos { get; } = [];

    static (bool B, bool C, bool D) Modelos(ModeloDaBarra modelo) => (modelo == ModeloDaBarra.B, modelo == ModeloDaBarra.C, modelo == ModeloDaBarra.D);

    public int TotalMarcados => _projetos.Marcados.Count;


    public void Dispose()
    {
        _projetos.Alterado -= AoAlterarProjetos;
        _configuracao.Alterado -= AoAlterarProjetos;
    }

    /// <summary>
    /// Clique no grupo deixa a seleção só com ele (ou limpa, se já era só ele); Shift soma o grupo à seleção
    /// ou o tira dela quando já está inteiro marcado.
    /// </summary>
    public void AlternarGrupo(ItemDeGrupo grupo, bool somar)
    {
        if (grupo.Total == 0) return;
        if (somar)
        {
            _projetos.MarcarGrupo(grupo.Id, !grupo.Completo);
            return;
        }

        var soEle = grupo.Completo && TotalMarcados == grupo.Total;
        _projetos.MarcarGrupo(GruposEspeciais.Todos, false);
        if (!soEle) _projetos.MarcarGrupo(grupo.Id, true);
    }

    [RelayCommand]
    void LimparSelecao() => _projetos.MarcarGrupo(GruposEspeciais.Todos, false);

    // ---- ordem dos grupos ----

    /// <summary>"Sem grupo" e "Todos os projetos" ficam sempre no fim: não se movem nem recebem outro grupo.</summary>
    public static bool Movel(ItemDeGrupo grupo) => grupo.Id is not GruposEspeciais.Todos and not GruposEspeciais.SemGrupo;

    /// <summary>O grupo visível acima (<paramref name="passo"/> &lt; 0) ou abaixo; nulo na ponta.</summary>
    public ItemDeGrupo? Vizinho(ItemDeGrupo grupo, int passo)
    {
        var moveis = Grupos.Where(Movel).ToList();
        var indice = moveis.IndexOf(grupo);
        var vizinho = indice + Math.Sign(passo);
        return indice < 0 || vizinho < 0 || vizinho >= moveis.Count ? null : moveis[vizinho];
    }

    public bool MoverGrupo(ItemDeGrupo grupo, int passo) => Vizinho(grupo, passo) is { } alvo && MoverGrupo(grupo, alvo, depois: passo > 0);

    /// <summary>
    /// Põe <paramref name="origem"/> antes ou depois de <paramref name="alvo"/> e grava no catálogo. A posição vem do catálogo inteiro:
    /// grupos sem projeto não aparecem na lateral, mas continuam na lista.
    /// </summary>
    public bool MoverGrupo(ItemDeGrupo origem, ItemDeGrupo alvo, bool depois)
    {
        if (!Movel(origem) || !Movel(alvo) || origem.Id == alvo.Id) return false;
        var catalogo = _configuracao.Catalogo;
        var indice = catalogo.Grupos.Where(g => g.Id != origem.Id).Select(g => g.Id).ToList().IndexOf(alvo.Id);
        if (indice < 0) return false;
        var novo = catalogo.MoverGrupo(origem.Id, indice + (depois ? 1 : 0));
        return !ReferenceEquals(novo, catalogo) && _configuracao.Salvar(novo).EhOk;
    }

    [RelayCommand]
    public void Alternar()
    {
        Recolhida = !Recolhida;
        _preferencias.Alterar(p => p with { BarraRecolhida = Recolhida });
    }

    void AoAlterarProjetos(object? origem, EventArgs e)
    {
        if (Grupos.Count == 0 || Grupos.Any(g => g.Total != Contar(g.Id)) || NomesDiferentes()) Reconstruir();
        else Atualizar();
        OnPropertyChanged(nameof(TotalMarcados));
    }

    bool NomesDiferentes() => !Grupos.Select(g => (g.Id, g.Nome)).SequenceEqual(IdsVisiveis().Select(id => (id, NomeDoGrupo(id))));

    string NomeDoGrupo(string id) => id == GruposEspeciais.Todos ? Textos.Ler("GrupoTodosOsProjetos") : _configuracao.Catalogo.NomeDoGrupo(id);

    IEnumerable<string> IdsVisiveis()
    {
        foreach (var grupo in _configuracao.Catalogo.Grupos)
            if (Contar(grupo.Id) > 0) yield return grupo.Id;
        if (Contar(GruposEspeciais.SemGrupo) > 0) yield return GruposEspeciais.SemGrupo;
        yield return GruposEspeciais.Todos;
    }

    void Reconstruir()
    {
        var tons = TonsDosGrupos(_configuracao.Catalogo.Grupos);
        Grupos.Clear();
        foreach (var id in IdsVisiveis())
        {
            Grupos.Add(new ItemDeGrupo(id, NomeDoGrupo(id), tons[id]) { Saude = SaudeDoGrupo.Contar(_projetos.DoGrupo(id), _saude) });
        }

        Atualizar();
    }

    internal static Dictionary<string, TomDeCor> TonsDosGrupos(IReadOnlyList<GrupoDeProjetos> grupos)
    {
        var tons = new Dictionary<string, TomDeCor>(StringComparer.OrdinalIgnoreCase)
        {
            [GruposEspeciais.Todos] = TomDeCor.Destaque,
            [GruposEspeciais.SemGrupo] = TomDeCor.Neutro,
        };
        var indice = 0;
        foreach (var grupo in grupos)
        {
            var tom = GradeDeProjetosViewModel.TomDaFamilia(grupo.Familia);
            if (tom == TomDeCor.Destaque)
                tom = _tonsDosGruposPersonalizados[indice++ % _tonsDosGruposPersonalizados.Length];
            tons.TryAdd(grupo.Id, tom);
        }

        return tons;
    }

    void Atualizar()
    {
        var marcados = _projetos.Marcados.Select(p => p.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var grupo in Grupos)
        {
            var doGrupo = _projetos.DoGrupo(grupo.Id);
            (grupo.Total, grupo.Marcados) = (doGrupo.Count, doGrupo.Count(p => marcados.Contains(p.Caminho)));
        }
    }

    /// <summary>Depois de cada leitura da grade: a barra de cada grupo passa a mostrar limpos, alterados e atenção.</summary>
    public void AtualizarSaude(IReadOnlyDictionary<string, SaudeDoProjeto> saude)
    {
        _saude = saude;
        foreach (var grupo in Grupos) grupo.Saude = SaudeDoGrupo.Contar(_projetos.DoGrupo(grupo.Id), saude);
    }

    /// <summary>Cartão "Esquecidos": aparece se há stash guardado ou branch para limpar.</summary>
    public bool TemEsquecidos => TemStashes || TemBranchesParaLimpar;

    /// <summary>
    /// Recolhido pelo cabeçalho (lembrado): fica só a linha "Esquecidos" com o resumo. Quem tem muitos stashes não perde a lateral.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DicaDosEsquecidos))]
    bool _esquecidosRecolhidos;

    public string DicaDosEsquecidos => Textos.Ler(EsquecidosRecolhidos ? "EsquecidosExpandir" : "EsquecidosRecolher");

    partial void OnEsquecidosRecolhidosChanged(bool value) => _preferencias.Alterar(p => p with { EsquecidosRecolhidos = value });

    /// <summary>"12 branches · 9 stashes", no cabeçalho do cartão recolhido.</summary>
    [ObservableProperty]
    string _resumoDosEsquecidos = "";

    /// <summary>Expandido, a lista mostra os stashes mais antigos; "+N mais" mostra o resto ali mesmo.</summary>
    public const int StashesNaLateral = 5;

    /// <summary>Os stashes da lista: os <see cref="StashesNaLateral"/> mais antigos ou, depois de "+N mais", todos.</summary>
    public ObservableCollection<StashDaLateral> StashesVisiveis { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDosOutrosStashes))]
    bool _todosOsStashes;

    partial void OnTodosOsStashesChanged(bool value) => MostrarStashes();

    public bool TemMaisStashes => Stashes.Count > StashesNaLateral;

    public string TextoDosOutrosStashes => TodosOsStashes ? Textos.Ler("EsquecidosMostrarMenos")
        : Textos.Formatar("EsquecidosMais", Stashes.Count - StashesNaLateral);

    void MostrarStashes()
    {
        StashesVisiveis.Clear();
        foreach (var stash in TodosOsStashes ? Stashes : Stashes.Take(StashesNaLateral)) StashesVisiveis.Add(stash);
        OnPropertyChanged(nameof(TemMaisStashes));
        OnPropertyChanged(nameof(TextoDosOutrosStashes));
    }

    void ResumirEsquecidos()
    {
        var partes = new List<string>();
        if (TemBranchesParaLimpar) partes.Add(GitStation.Core.Plural.De(_branchesParaLimpar, "Branches"));
        if (Stashes.Count > 0) partes.Add(GitStation.Core.Plural.De(Stashes.Sum(s => s.Quantidade), "EsquecidosStashes"));
        ResumoDosEsquecidos = string.Join(" · ", partes);
    }

    int _branchesParaLimpar;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemEsquecidos))]
    bool _temBranchesParaLimpar;

    /// <summary>"5 branches em 3 projetos".</summary>
    [ObservableProperty]
    string _textoDasBranches = "";

    [ObservableProperty]
    string _dicaDasBranches = "";

    /// <summary>Os projetos que a limpeza vai examinar quando a linha for clicada.</summary>
    public IReadOnlyList<Projeto> ProjetosParaLimpar { get; private set; } = [];

    /// <summary>Depois de cada leitura da grade. Sem nada para limpar, a linha some.</summary>
    public void AtualizarBranchesParaLimpar(IReadOnlyList<(Projeto Projeto, BranchesSobrando Branches)> lidos)
    {
        ProjetosParaLimpar = [.. lidos.Select(l => l.Projeto)];
        var (sumiu, backups) = (lidos.Sum(l => l.Branches.UpstreamSumiu), lidos.Sum(l => l.Branches.BackupsAntigos));
        var projetos = GitStation.Core.Plural.De(lidos.Count, "EmProjetos");
        TextoDasBranches = Textos.Formatar("BranchesParaLimparQuantidade", GitStation.Core.Plural.De(sumiu + backups, "Branches"), projetos);
        DicaDasBranches = Textos.Formatar("BranchesParaLimparDica", sumiu, backups, projetos);
        TemBranchesParaLimpar = sumiu + backups > 0;
        _branchesParaLimpar = sumiu + backups;
        ResumirEsquecidos();
    }

    /// <summary>Projetos com stash guardado, o mais antigo primeiro.</summary>
    public ObservableCollection<StashDaLateral> Stashes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemEsquecidos))]
    bool _temStashes;

    /// <summary>Depois de cada leitura da grade. Sem nenhum stash, o cartão some.</summary>
    public void AtualizarStashes(IReadOnlyList<(Projeto Projeto, StashesDoProjeto Stashes)> lidos, DateTimeOffset agora)
    {
        Stashes.Clear();
        foreach (var (projeto, stashes) in lidos.OrderBy(l => l.Stashes.MaisAntigo).ThenBy(l => l.Projeto.Nome, StringComparer.CurrentCultureIgnoreCase))
            Stashes.Add(new StashDaLateral(projeto, stashes, agora));
        TemStashes = Stashes.Count > 0;
        MostrarStashes();
        ResumirEsquecidos();
    }

    int Contar(string id) => _projetos.DoGrupo(id).Count;
}
