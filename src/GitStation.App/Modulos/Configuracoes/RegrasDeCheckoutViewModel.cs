using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.Core.Configuracoes;

namespace GitStation.App.Modulos.Configuracoes;

/// <summary>Uma regra de checkout em edição: só texto e escolhas da tela. Validar e gravar é com o Core.</summary>
public sealed partial class AlinhamentoEditavel : ObservableObject
{
    [ObservableProperty]
    string _nome = "";

    [ObservableProperty]
    string _origens = "";

    [ObservableProperty]
    string _xml = "pom.xml";

    [ObservableProperty]
    string _propriedade = "properties/version";

    [ObservableProperty]
    OpcaoDeLista? _destino;

    public static AlinhamentoEditavel De(AlinhamentoDeGrupo regra, IReadOnlyList<OpcaoDeLista> grupos) => new()
    {
        Nome = regra.Nome,
        Origens = string.Join(Environment.NewLine, regra.Origens),
        Xml = regra.ArquivoXml,
        Propriedade = regra.Propriedade,
        Destino = grupos.FirstOrDefault(g => g.Id == regra.GrupoDestino),
    };

    public AlinhamentoDeGrupo Montar() => new()
    {
        Nome = Nome.Trim(),
        Origens = Origens.Replace("\r", "").Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        ArquivoXml = Xml.Trim(),
        Propriedade = Propriedade.Trim(),
        GrupoDestino = Destino?.Id ?? "",
    };
}

/// <summary>Seção "Regras de checkout": o interruptor geral e a lista de regras (adicionar, remover, editar).</summary>
public sealed partial class RegrasDeCheckoutViewModel : ObservableObject
{
    [ObservableProperty]
    bool _ligada;

    public ObservableCollection<AlinhamentoEditavel> Regras { get; } = [];

    public IReadOnlyList<OpcaoDeLista> Grupos { get; private set; } = [];

    public void Carregar(RegraDeCheckout regra, IReadOnlyList<OpcaoDeLista> grupos)
    {
        Grupos = grupos;
        OnPropertyChanged(nameof(Grupos));
        Ligada = regra.Ligada;
        Regras.Clear();
        foreach (var alinhamento in regra.Todos) Regras.Add(AlinhamentoEditavel.De(alinhamento, grupos));
    }

    /// <summary>Grupos mudaram (criados ou renomeados na seção Grupos): cada regra mantém o destino pelo id.</summary>
    public void AtualizarGrupos(IReadOnlyList<OpcaoDeLista> grupos)
    {
        Grupos = grupos;
        OnPropertyChanged(nameof(Grupos));
        foreach (var regra in Regras) regra.Destino = grupos.FirstOrDefault(g => g.Id == regra.Destino?.Id);
    }

    public RegraDeCheckout Montar() => RegraDeCheckout.Com(Ligada, [.. Regras.Select(r => r.Montar())]);

    [RelayCommand]
    void Adicionar() => Regras.Add(new AlinhamentoEditavel { Nome = $"Regra {Regras.Count + 1}" });

    [RelayCommand]
    void Remover(AlinhamentoEditavel? regra)
    {
        if (regra is not null) Regras.Remove(regra);
    }
}
