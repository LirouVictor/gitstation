using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Reorganiza os mesmos controles, mantendo busca, comandos e seleção durante o redimensionamento.</summary>
public sealed class CabecalhoDeProjetos : Grid
{
    const double LarguraDaBuscaEmLinha = 160;
    const double MargemDasAcoesEmLinha = 6;
    const double EspacoEntreAcoesEmLinha = 2;
    const double RecuoDoCartaoDeAcoes = 8;

    static readonly DependencyPropertyKey EmUmaLinhaKey = DependencyProperty.RegisterReadOnly(
        nameof(EmUmaLinha), typeof(bool), typeof(CabecalhoDeProjetos),
        new PropertyMetadata(false, (objeto, _) => ((CabecalhoDeProjetos)objeto).MudouUmaLinha?.Invoke()));

    public static readonly DependencyProperty EmUmaLinhaProperty = EmUmaLinhaKey.DependencyProperty;

    static readonly DependencyPropertyKey ResumoAoLadoDasAcoesKey = DependencyProperty.RegisterReadOnly(
        nameof(ResumoAoLadoDasAcoes), typeof(bool), typeof(CabecalhoDeProjetos), new PropertyMetadata(false));

    public static readonly DependencyProperty ResumoAoLadoDasAcoesProperty = ResumoAoLadoDasAcoesKey.DependencyProperty;

    FrameworkElement _titulo = null!;
    FrameworkElement _atualizar = null!;
    Border _acoes = null!;
    WrapPanel _resumo = null!;
    BarraDePilulas _pilulas = null!;
    bool _preferirUmaLinha;
    bool _acoesFlutuantes;
    bool _semBusca;

    public bool EmUmaLinha => (bool)GetValue(EmUmaLinhaProperty);

    public bool ResumoAoLadoDasAcoes => (bool)GetValue(ResumoAoLadoDasAcoesProperty);

    internal event Action? MudouUmaLinha;

    internal void Configurar(FrameworkElement titulo, FrameworkElement atualizar, Border acoes, WrapPanel resumo, BarraDePilulas pilulas) =>
        (_titulo, _atualizar, _acoes, _resumo, _pilulas) = (titulo, atualizar, acoes, resumo, pilulas);

    /// <summary>Opção Barra de ações flutuante: o cartão de ações sai do cabeçalho, que fica no arranjo de duas linhas.</summary>
    internal bool AcoesFlutuantes
    {
        get => _acoesFlutuantes;
        set
        {
            if (_acoesFlutuantes == value) return;
            _acoesFlutuantes = value;
            InvalidateMeasure();
        }
    }

    /// <summary>Opção Busca única: a busca de projeto sai do cabeçalho e a coluna dela some.</summary>
    internal bool SemBusca
    {
        get => _semBusca;
        set
        {
            if (_semBusca == value) return;
            _semBusca = value;
            PosicionarAcoes(EmUmaLinha, ResumoAoLadoDasAcoes);
            InvalidateMeasure();
        }
    }

    double LarguraDaBusca => _semBusca ? 0 : LarguraDaBuscaEmLinha;

    internal void PreferirUmaLinha(bool valor)
    {
        if (_preferirUmaLinha == valor) return;
        _preferirUmaLinha = valor;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var (emUmaLinha, resumoAoLado) = _preferirUmaLinha && !_acoesFlutuantes ? MedirDisposicao(constraint.Width) : (false, false);
        if (EmUmaLinha != emUmaLinha || ResumoAoLadoDasAcoes != resumoAoLado) PosicionarAcoes(emUmaLinha, resumoAoLado);
        return base.MeasureOverride(constraint);
    }

    (bool EmUmaLinha, bool ResumoAoLado) MedirDisposicao(double largura)
    {
        var infinito = new Size(double.PositiveInfinity, double.PositiveInfinity);
        _titulo.Measure(infinito);
        _atualizar.Measure(infinito);
        _resumo.Measure(infinito);
        var acoes = _resumo.DesiredSize.Width + _pilulas.LarguraCompacta(EspacoEntreAcoesEmLinha);
        var emUmaLinha = largura >= _titulo.DesiredSize.Width + _atualizar.DesiredSize.Width
            + LarguraDaBusca + (2 * MargemDasAcoesEmLinha) + acoes;
        var cabeNoCartao = largura >= acoes + (2 * (RecuoDoCartaoDeAcoes + 1));
        return (emUmaLinha, emUmaLinha || cabeNoCartao);
    }

    void PosicionarAcoes(bool emUmaLinha, bool resumoAoLado)
    {
        ColumnDefinitions[1].Width = emUmaLinha ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ColumnDefinitions[2].Width = emUmaLinha ? new GridLength(LarguraDaBusca) : new GridLength(1, GridUnitType.Star);
        SetRow(_acoes, emUmaLinha ? 0 : 1);
        SetColumn(_acoes, emUmaLinha ? 1 : 0);
        SetColumnSpan(_acoes, emUmaLinha ? 1 : 4);
        _acoes.Margin = emUmaLinha ? new Thickness(MargemDasAcoesEmLinha, 0, MargemDasAcoesEmLinha, 0) : new Thickness(0, 8, 0, 0);
        KeyboardNavigation.SetTabIndex(_acoes, emUmaLinha ? 0 : int.MaxValue);
        SetColumnSpan(_resumo, resumoAoLado ? 1 : 2);
        SetColumnSpan(_pilulas, resumoAoLado ? 1 : 2);
        SetColumn(_pilulas, resumoAoLado ? 1 : 0);
        SetRow(_pilulas, resumoAoLado ? 0 : 1);
        if (resumoAoLado) _pilulas.Espaco = EspacoEntreAcoesEmLinha;
        else _pilulas.ClearValue(BarraDePilulas.EspacoProperty);
        SetValue(EmUmaLinhaKey, emUmaLinha);
        SetValue(ResumoAoLadoDasAcoesKey, resumoAoLado);
    }
}
