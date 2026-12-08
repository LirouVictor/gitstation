using CommunityToolkit.Mvvm.ComponentModel;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Um grupo da barra lateral: bolinha na cor do grupo, "marcados/total" e a barra de progresso da seleção.</summary>
public sealed partial class ItemDeGrupo(string id, string nome, TomDeCor tom) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Texto), nameof(Fracao), nameof(Completo), nameof(Parcial))]
    int _marcados;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Texto), nameof(Fracao), nameof(Completo), nameof(Parcial))]
    int _total;

    /// <summary>Saúde do grupo (barra segmentada da lateral): limpos, alterados e que pedem atenção.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Dica))]
    SaudeDoGrupo _saude;

    public string Id { get; } = id;

    public string Nome { get; } = nome;

    public TomDeCor Tom { get; } = tom;

    public bool EhTodos => Id == GruposEspeciais.Todos;

    public string Texto => $"{Marcados}/{Total}";

    public double Fracao => Total == 0 ? 0 : (double)Marcados / Total;

    public bool Completo => Total > 0 && Marcados == Total;

    public bool Parcial => Marcados > 0 && Marcados < Total;

    public string Dica => Saude.Lidos == 0 ? DicaDeSelecao
        : $"{DicaDeSelecao}{Environment.NewLine}{Textos.Formatar("SaudeDica", Saude.Limpos, Saude.Alterados, Saude.Atencao)}";

    string DicaDeSelecao => BarraLateralViewModel.Movel(this)
        ? $"{Textos.Formatar("GrupoDicaSelecao", Nome)}{Environment.NewLine}{Textos.Ler("GrupoDicaArrastar")}"
        : Textos.Formatar("GrupoDicaSelecao", Nome);
}
