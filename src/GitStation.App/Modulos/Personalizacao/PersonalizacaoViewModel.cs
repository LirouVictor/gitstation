using GitStation.Core;
using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Tema;
using GitStation.App.Localizacao;
using GitStation.Core.Comandos;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Modulos.Personalizacao;

public sealed record AmostraDeCor(string Hex, Brush Pincel);

/// <summary>Um tema do programa visto como "família": o par escuro/claro com o mesmo nome.</summary>
public sealed record FamiliaDeTema(string IdEscuro, string IdClaro, string Nome)
{
    /// <summary>A família do par escuro/claro do programa chama "GitStation": "Escuro" confundia quando o tema escolhido era o Claro.</summary>
    public static FamiliaDeTema De(DefinicaoDeTema escuro) => new(escuro.Id, escuro.Par,
        escuro.Id == CatalogoDeTemas.IdEscuro ? "GitStation" : escuro.Nome.Replace(Localizacao.Textos.Ler("TemaSufixoEscuro"), "", StringComparison.OrdinalIgnoreCase));
}

public sealed record LinhaDeAtalho(string Id, string Texto, string Grupo, string? Atalho, bool Personalizado)
{
    public string AtalhoTexto => Atalho ?? "";

    public bool TemAtalho => Atalho is not null;
}

/// <summary>
/// Seções Aparência e Atalhos das Configurações. Cada opção vale na hora (grava pelo <see cref="ServicoDeAparencia"/>), para
/// ver o resultado; o Salvar das Configurações confirma e o Descartar volta ao que estava ao abrir (ou no último Salvar).
/// Atalhos: o gesto capturado é validado pelo <see cref="MapaDeAtalhos"/> (conflito, tecla sozinha).
/// </summary>
public sealed partial class PersonalizacaoViewModel : ObservableObject
{
    static readonly string[] _cores = ["#3574F0", "#0096C7", "#00A878", "#7C3AED", "#D6336C", "#E8590C", "#F59F00", "#6C757D"];

    readonly ServicoDeAparencia _aparencia;
    readonly IPreferenciasDeAparencia _preferencias;
    readonly IServicoDeTema _tema;
    readonly ServicoDeAtalhos _atalhos;
    readonly ICatalogoDeComandos _comandos;
    readonly Inicializacao.IReinicioDoApp? _reinicio;


    [ObservableProperty]
    LinhaDeAtalho? _selecionada;

    [ObservableProperty]
    string _filtroDeAtalhos = "";

    [ObservableProperty]
    string _mensagemDeAtalho = "";

    [ObservableProperty]
    string _campoDeCor = "";

    [ObservableProperty]
    string _mensagemDeCor = "";

    PreferenciasDeAparencia _salvas;
    string _temaSalvo;

    public PersonalizacaoViewModel(
        ServicoDeAparencia aparencia, IPreferenciasDeAparencia preferencias, IServicoDeTema tema, ICatalogoDeTemas catalogo,
        ServicoDeAtalhos atalhos, ICatalogoDeComandos comandos, Inicializacao.IReinicioDoApp? reinicio = null)
    {
        (_aparencia, _tema, _atalhos, _comandos, _reinicio) = (aparencia, tema, atalhos, comandos, reinicio);
        _preferencias = preferencias;
        Familias = [.. catalogo.Todos.Where(t => t.Escuro).Select(FamiliaDeTema.De)];
        Amostras = [.. _cores.Select(h => new AmostraDeCor(h, Pincel(h)))];
        TemasDoEditor = Diff.Monaco.TemasDoEditor.Todos;
        _preferencias.Alterado += AoMudarPreferencias;
        CampoDeCor = Preferencias.CorDeDestaque ?? "";
        (_salvas, _temaSalvo) = (Preferencias, _tema.Escolhido.Id);
        FontesDoEditor = [FamiliaDoEditor];
        Reconstruir();
        CarregarFontesAsync().SemEsperar();
    }

    public IReadOnlyList<FamiliaDeTema> Familias { get; }

    public IReadOnlyList<AmostraDeCor> Amostras { get; }

    public IReadOnlyList<Diff.Monaco.TemaDoEditor> TemasDoEditor { get; }

    /// <summary>Tema do Monaco no diff e no conflito; as janelas abertas trocam na hora.</summary>
    public Diff.Monaco.TemaDoEditor TemaDoEditor
    {
        get => Diff.Monaco.TemasDoEditor.Buscar(Preferencias.TemaDoEditor);
        set => _aparencia.Alterar(p => p with { TemaDoEditor = value?.Id });
    }

    public PreviaDoEditor PreviaDoEditor => PreviaDoEditor.De(TemaDoEditor.Paleta(_tema.Atual));

    // ---- fonte do editor (diff, conflito e prévia do Explorador) ----

    /// <summary>Monoespaçadas instaladas; começa só com a escolhida e se completa quando a leitura das fontes termina.</summary>
    public ObservableCollection<string> FontesDoEditor { get; }

    public IReadOnlyList<int> TamanhosDoEditor { get; } = FonteDoEditor.Tamanhos;

    public string FamiliaDoEditor
    {
        get => FonteDoEditor.De(Preferencias).Familia;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == FamiliaDoEditor) return;
            _aparencia.Alterar(p => p with { FamiliaDoEditor = value == FonteDoEditor.FamiliaPadrao ? null : value });
        }
    }

    public int TamanhoDoEditor
    {
        get => FonteDoEditor.De(Preferencias).Tamanho;
        set => _aparencia.Alterar(p => p with { TamanhoDoEditor = value });
    }

    public bool LigadurasNoEditor
    {
        get => Preferencias.LigadurasNoEditor;
        set => _aparencia.Alterar(p => p with { LigadurasNoEditor = value });
    }

    /// <summary>A prévia usa a mesma família (com as alternativas) e o mesmo tamanho do editor.</summary>
    public FontFamily FonteDaPrevia => new(string.Join(", ", FonteDoEditor.De(Preferencias).ComAlternativas()));

    async Task CarregarFontesAsync()
    {
        IReadOnlyList<string> instaladas;
        try { instaladas = await FontesMonoespacadas.InstaladasAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException) { return; }

        CompletarFontes(instaladas);
    }

    internal void CompletarFontes(IReadOnlyList<string> instaladas)
    {
        // Remover e recolocar a fonte selecionada faz o ComboBox perder a seleção durante a atualização.
        var lista = FontesMonoespacadas.Ordenar([.. FontesDoEditor, .. instaladas]);
        for (var i = 0; i < lista.Count; i++)
            if (i == FontesDoEditor.Count || FontesDoEditor[i] != lista[i])
                FontesDoEditor.Insert(i, lista[i]);
    }

    // ---- salvar e descartar (botões das Configurações) ----

    /// <summary>Algo mudou desde a abertura ou o último Salvar (ícones à parte: a seção deles grava sozinha).</summary>
    public bool TemAlteracoes => Preferencias with { Icones = _salvas.Icones } != _salvas || _tema.Escolhido.Id != _temaSalvo;

    public void MarcarComoSalvo() => (_salvas, _temaSalvo) = (Preferencias, _tema.Escolhido.Id);

    /// <summary>Volta tema, cores, fontes e atalhos ao estado salvo. Os ícones ficam como estão (os arquivos já foram copiados ou apagados).</summary>
    public void Descartar()
    {
        if (!TemAlteracoes) return;
        if (_tema.Escolhido.Id != _temaSalvo) _tema.Trocar(_temaSalvo);
        var icones = Preferencias.Icones;
        _aparencia.Alterar(_ => _salvas with { Icones = icones });
        CampoDeCor = Preferencias.CorDeDestaque ?? "";
        MensagemDeCor = MensagemDeAtalho = "";
        OnPropertyChanged(string.Empty);
    }

    public ObservableCollection<LinhaDeAtalho> Atalhos { get; } = [];

    PreferenciasDeAparencia Preferencias => _aparencia.Atual;

    public ModoDeTema Modo
    {
        get => Preferencias.Modo ?? (_tema.Escolhido.Escuro ? ModoDeTema.Escuro : ModoDeTema.Claro);
        set => _aparencia.Alterar(p => p with { Modo = value });
    }

    public FamiliaDeTema? Familia
    {
        get => Familias.FirstOrDefault(f => f.IdEscuro == _tema.Escolhido.Id || f.IdClaro == _tema.Escolhido.Id);
        set
        {
            if (value is null) return;
            _tema.Trocar(_tema.Escolhido.Escuro ? value.IdEscuro : value.IdClaro);
            OnPropertyChanged(nameof(Modo));
            OnPropertyChanged(nameof(PreviaDoEditor));
        }
    }

    public Densidade Densidade
    {
        get => Preferencias.Densidade;
        set => _aparencia.Alterar(p => p with { Densidade = value });
    }

    public TamanhoDeFonte Fonte
    {
        get => Preferencias.Fonte;
        set => _aparencia.Alterar(p => p with { Fonte = value });
    }

    public ModeloDaBarra Barra
    {
        get => Preferencias.Barra;
        set => _aparencia.Alterar(p => p with { Barra = value });
    }

    public ModeloDoCabecalhoDeProjetos CabecalhoDeProjetos
    {
        get => Preferencias.CabecalhoDeProjetos;
        set => _aparencia.Alterar(p => p with { CabecalhoDeProjetos = value });
    }

    public bool LateralClara
    {
        get => Preferencias.LateralClara;
        set => _aparencia.Alterar(p => p with { LateralClara = value });
    }

    public bool BarraDeAcoesFlutuante
    {
        get => Preferencias.BarraDeAcoesFlutuante;
        set => _aparencia.Alterar(p => p with { BarraDeAcoesFlutuante = value });
    }

    public bool AgruparProjetosPorGrupo
    {
        get => Preferencias.AgruparProjetosPorGrupo;
        set => _aparencia.Alterar(p => p with { AgruparProjetosPorGrupo = value });
    }

    public bool LinhasDetalhadas
    {
        get => Preferencias.LinhasDetalhadas;
        set => _aparencia.Alterar(p => p with { LinhasDetalhadas = value });
    }

    public bool OutrosGruposNaLinha
    {
        get => Preferencias.OutrosGruposNaLinha;
        set => _aparencia.Alterar(p => p with { OutrosGruposNaLinha = value });
    }

    public bool SaidaEmFaixa
    {
        get => Preferencias.SaidaEmFaixa;
        set => _aparencia.Alterar(p => p with { SaidaEmFaixa = value });
    }

    public bool PainelDeAtividades
    {
        get => Preferencias.PainelDeAtividades;
        set => _aparencia.Alterar(p => p with { PainelDeAtividades = value });
    }

    public bool BuscaUnica
    {
        get => Preferencias.BuscaUnica;
        set => _aparencia.Alterar(p => p with { BuscaUnica = value });
    }

    public bool ReduzirMovimento
    {
        get => Preferencias.ReduzirMovimento;
        set => _aparencia.Alterar(p => p with { ReduzirMovimento = value });
    }

    public string DestaqueAtual => Preferencias.CorDeDestaque ?? Textos.Ler("DestaquePadraoDoTema");

    [RelayCommand]
    void EscolherCor(string hex)
    {
        _aparencia.Alterar(p => p with { CorDeDestaque = hex });
        CampoDeCor = hex;
        MensagemDeCor = "";
    }

    [RelayCommand]
    void AplicarCampoDeCor()
    {
        if (string.IsNullOrWhiteSpace(CampoDeCor)) { CorPadrao(); return; }
        if (MedidasDeAparencia.NormalizarCor(CampoDeCor) is not { } cor)
        {
            MensagemDeCor = Textos.Ler("CorFormato");
            return;
        }

        EscolherCor(cor);
    }

    [RelayCommand]
    void CorPadrao()
    {
        _aparencia.Alterar(p => p with { CorDeDestaque = null });
        CampoDeCor = "";
        MensagemDeCor = "";
    }

    internal void Desligar() => _preferencias.Alterado -= AoMudarPreferencias;

    void AoMudarPreferencias(PreferenciasDeAparencia preferencias) => Atualizar();

    void Atualizar()
    {
        OnPropertyChanged(string.Empty);
        Reconstruir();
    }

    static SolidColorBrush Pincel(string hex)
    {
        var cor = AjusteDeDestaque.Ler(hex)!.Value;
        var pincel = new SolidColorBrush(cor);
        pincel.Freeze();
        return pincel;
    }
}
