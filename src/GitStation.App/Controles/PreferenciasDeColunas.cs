using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.App.Localizacao;

namespace GitStation.App.Controles;

internal enum GradeComLayout { Projetos, Commits }

public sealed record ColunaPreferida(string Id, double Largura, DataGridLengthUnitType Unidade, bool Oculta = false);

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
    Func<string, bool>? _cabeNaGrade;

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

    internal void AdicionarMenuAoCabecalho(Func<string, bool>? cabeNaGrade = null)
    {
        var menu = new ContextMenu();
        menu.Items.Add(ItemParaRestaurar());
        _cabeNaGrade = cabeNaGrade;
        if (cabeNaGrade is not null)
        {
            menu.Opened += (_, _) => PreencherMenu(menu);
            AtualizarVisibilidade();
        }
        var estilo = new Style(typeof(DataGridColumnHeader), _grade.ColumnHeaderStyle);
        estilo.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, menu));
        _grade.ColumnHeaderStyle = estilo;
    }

    void PreencherMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        var layout = LayoutAtual();
        foreach (var (id, coluna, _) in _padroes.OrderBy(p => p.Coluna.DisplayIndex))
        {
            if (id == "mensagem") continue;
            var item = new Wpf.Ui.Controls.MenuItem
            {
                Header = coluna.Header, IsCheckable = true, StaysOpenOnClick = true,
                IsChecked = !layout.First(p => p.Id == id).Oculta,
            };
            if (_cabeNaGrade?.Invoke(id) == false) item.ToolTip = Textos.Ler("GradeColunaJanelaMaisLarga");
            item.Click += (_, _) => _preferencias.SalvarColunas(_tipo, LayoutAtual()
                .Select(p => p.Id == id ? p with { Oculta = !item.IsChecked } : p).ToArray());
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemParaRestaurar());
    }

    internal void AtualizarVisibilidade()
    {
        if (_cabeNaGrade is not { } cabe) return;
        var salvas = _preferencias.LerColunas(_tipo) ?? [];
        foreach (var (id, coluna, _) in _padroes)
            coluna.Visibility = cabe(id) && (id == "mensagem" || !salvas.Any(p => p is { Oculta: true } && p.Id == id))
                ? Visibility.Visible : Visibility.Collapsed;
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
        AtualizarVisibilidade();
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

    ColunaPreferida[] LayoutAtual()
    {
        var salvas = _preferencias.LerColunas(_tipo) ?? [];
        return [.. _padroes.OrderBy(p => p.Coluna.DisplayIndex)
            .Select(p => new ColunaPreferida(p.Id, p.Coluna.Width.Value, p.Coluna.Width.UnitType,
                salvas.Any(s => s is { Oculta: true } && s.Id == p.Id)))];
    }

    void Salvar()
    {
        var layout = LayoutAtual();
        if (_preferencias.LerColunas(_tipo)?.SequenceEqual(layout) != true) _preferencias.SalvarColunas(_tipo, layout);
    }
}
