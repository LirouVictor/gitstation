using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Localizacao;

namespace GitStation.App.Controles;

internal enum GradeComLayout { Projetos, Commits }

public sealed record ColunaPreferida(string Id, double Largura, DataGridLengthUnitType Unidade);

/// <summary>Grava somente gestos no cabeçalho e reaplica o layout às outras grades do mesmo tipo.</summary>
public sealed class PreferenciasDeColunas
{
    public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached(
        "Id", typeof(string), typeof(PreferenciasDeColunas), new PropertyMetadata(""));

    public static string GetId(DependencyObject elemento) => (string)elemento.GetValue(IdProperty);
    public static void SetId(DependencyObject elemento, string id) => elemento.SetValue(IdProperty, id);

    readonly GradePadrao _grade;
    readonly PreferenciasDaJanelaServico _preferencias;
    readonly GradeComLayout _tipo;
    readonly (string Id, DataGridColumn Coluna, DataGridLength Largura)[] _padroes;

    internal PreferenciasDeColunas(GradePadrao grade, PreferenciasDaJanelaServico preferencias, GradeComLayout tipo, int fixas)
    {
        (_grade, _preferencias, _tipo) = (grade, preferencias, tipo);
        _padroes = [.. grade.Columns.Skip(fixas).Select(coluna => (GetId(coluna), coluna, coluna.Width))];
        grade.CanUserReorderColumns = true;
        grade.CanUserResizeColumns = true;
        grade.FrozenColumnCount = fixas;
        foreach (var coluna in grade.Columns.Take(fixas)) coluna.CanUserReorder = coluna.CanUserResize = false;
        grade.ColumnReordered += (_, _) => Salvar();
        grade.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(AoConcluirArrasto), handledEventsToo: true);
        grade.AddHandler(Control.MouseDoubleClickEvent, new MouseButtonEventHandler(AoRedimensionarAutomatico), handledEventsToo: true);
        grade.Loaded += (_, _) => Carregar();
        grade.Unloaded += (_, _) => _preferencias.ColunasAlteradas -= AoMudarColunas;
        if (grade.IsLoaded) Carregar();
    }

    internal MenuItem ItemParaRestaurar()
    {
        var item = new Wpf.Ui.Controls.MenuItem { Header = Textos.Ler("ColunasRestaurar") };
        item.Click += (_, _) => _preferencias.SalvarColunas(_tipo, null);
        return item;
    }

    internal void AdicionarMenuAoCabecalho()
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemParaRestaurar());
        var estilo = new Style(typeof(DataGridColumnHeader), _grade.ColumnHeaderStyle);
        estilo.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, menu));
        _grade.ColumnHeaderStyle = estilo;
    }

    void Carregar()
    {
        _preferencias.ColunasAlteradas -= AoMudarColunas;
        _preferencias.ColunasAlteradas += AoMudarColunas;
        Aplicar();
    }

    void AoMudarColunas(GradeComLayout tipo)
    {
        if (tipo == _tipo) Aplicar();
    }

    void Aplicar()
    {
        var restantes = _padroes.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var indice = _grade.FrozenColumnCount;
        foreach (var salvo in _preferencias.LerColunas(_tipo) ?? [])
        {
            if (salvo?.Id is not { } id || !restantes.Remove(id, out var padrao)) continue;
            var largura = double.IsFinite(salvo.Largura) && salvo.Largura >= 0 && Enum.IsDefined(salvo.Unidade)
                ? new DataGridLength(salvo.Largura, salvo.Unidade) : padrao.Largura;
            Posicionar(padrao.Coluna, indice++, largura);
        }
        foreach (var padrao in _padroes)
            if (restantes.ContainsKey(padrao.Id)) Posicionar(padrao.Coluna, indice++, padrao.Largura);
    }

    static void Posicionar(DataGridColumn coluna, int indice, DataGridLength largura)
    {
        coluna.DisplayIndex = indice;
        if (coluna.Width.Value != largura.Value || coluna.Width.UnitType != largura.UnitType) coluna.Width = largura;
    }

    static bool EhAlcaDoCabecalho(object origem) => origem is Thumb { TemplatedParent: DataGridColumnHeader };

    void AoConcluirArrasto(object sender, DragCompletedEventArgs e)
    {
        if (!e.Canceled && EhAlcaDoCabecalho(e.OriginalSource)) Salvar();
    }

    void AoRedimensionarAutomatico(object sender, MouseButtonEventArgs e)
    {
        if (EhAlcaDoCabecalho(e.OriginalSource)) _grade.Dispatcher.InvokeAsync(Salvar);
    }

    void Salvar()
    {
        var layout = _padroes.OrderBy(p => p.Coluna.DisplayIndex)
            .Select(p => new ColunaPreferida(p.Id, p.Coluna.Width.Value, p.Coluna.Width.UnitType)).ToArray();
        if (_preferencias.LerColunas(_tipo)?.SequenceEqual(layout) != true) _preferencias.SalvarColunas(_tipo, layout);
    }
}
