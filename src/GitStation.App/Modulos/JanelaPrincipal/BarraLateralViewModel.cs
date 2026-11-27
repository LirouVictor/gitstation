using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitStation.App.Controles;
using GitStation.Core.Personalizacao;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Cartões da barra lateral: grupos (marcação em bloco), estado recolhido.</summary>
public sealed partial class BarraLateralViewModel : ObservableObject, IDisposable
{
    readonly IProjetos _projetos;
    readonly IConfiguracaoDeProjetos _configuracao;
    readonly PreferenciasDaJanelaServico _preferencias;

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

    string NomeDoGrupo(string id) => id == GruposEspeciais.Todos ? "Todos os projetos" : _configuracao.Catalogo.NomeDoGrupo(id);

    IEnumerable<string> IdsVisiveis()
    {
        foreach (var grupo in _configuracao.Catalogo.Grupos)
            if (Contar(grupo.Id) > 0) yield return grupo.Id;
        if (Contar(GruposEspeciais.SemGrupo) > 0) yield return GruposEspeciais.SemGrupo;
        yield return GruposEspeciais.Todos;
    }

    void Reconstruir()
    {
        Grupos.Clear();
        foreach (var id in IdsVisiveis())
        {
            var familia = _configuracao.Catalogo.Obter(id)?.Familia ?? "";
            var tom = id == GruposEspeciais.Todos ? TomDeCor.Destaque : id == GruposEspeciais.SemGrupo ? TomDeCor.Neutro : GradeDeProjetosViewModel.TomDaFamilia(familia);
            Grupos.Add(new ItemDeGrupo(id, NomeDoGrupo(id), tom));
        }

        Atualizar();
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

    int Contar(string id) => _projetos.DoGrupo(id).Count;
}
