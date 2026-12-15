using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>
/// Cartão de ações da tela de projetos. O contador de marcados vai para a linha das pílulas quando ali cabe sem tirar o nome
/// delas, ou quando elas já estão só com ícone (aí nada se perde e a tela ganha uma linha); senão, fica acima delas.
/// Reorganiza os mesmos controles: comandos e seleção continuam durante o redimensionamento.
/// </summary>
public sealed class CabecalhoDeProjetos : Grid
{
    // Padding do cartão (8) mais a borda (1), dos dois lados.
    const double RecuoDoCartao = 2 * (8 + 1);

    // Margem do contador ao lado das pílulas (o XAML põe 4 à esquerda e 14 à direita).
    const double MargemDoResumoAoLado = 4 + 14;

    static readonly DependencyPropertyKey ResumoAoLadoDasAcoesKey = DependencyProperty.RegisterReadOnly(
        nameof(ResumoAoLadoDasAcoes), typeof(bool), typeof(CabecalhoDeProjetos), new PropertyMetadata(false));

    public static readonly DependencyProperty ResumoAoLadoDasAcoesProperty = ResumoAoLadoDasAcoesKey.DependencyProperty;

    FrameworkElement _resumo = null!;
    BarraDePilulas _pilulas = null!;

    public bool ResumoAoLadoDasAcoes => (bool)GetValue(ResumoAoLadoDasAcoesProperty);

    internal void Configurar(FrameworkElement resumo, BarraDePilulas pilulas) => (_resumo, _pilulas) = (resumo, pilulas);

    /// <summary>
    /// Ao lado quando contador e pílulas com nome cabem juntos, ou quando nem as pílulas sozinhas cabem com nome (elas viram
    /// ícones de qualquer jeito) e o contador cabe ao lado dos ícones.
    /// </summary>
    internal static bool ResumoAoLado(double area, double resumo, double comNome, double soIcone) =>
        area >= resumo + comNome || (area < comNome && area >= resumo + soIcone);

    protected override Size MeasureOverride(Size constraint)
    {
        if (_resumo is not null && double.IsFinite(constraint.Width))
        {
            var infinito = new Size(double.PositiveInfinity, double.PositiveInfinity);
            _resumo.Measure(infinito);
            var resumo = _resumo.DesiredSize.Width - _resumo.Margin.Left - _resumo.Margin.Right + MargemDoResumoAoLado;
            var aoLado = ResumoAoLado(constraint.Width - RecuoDoCartao, resumo,
                _pilulas.LarguraCompleta(_pilulas.Espaco), _pilulas.LarguraCompacta(_pilulas.Espaco));
            if (aoLado != ResumoAoLadoDasAcoes) Posicionar(aoLado);
        }

        return base.MeasureOverride(constraint);
    }

    void Posicionar(bool aoLado)
    {
        SetColumnSpan(_resumo, aoLado ? 1 : 2);
        SetColumnSpan(_pilulas, aoLado ? 1 : 2);
        SetColumn(_pilulas, aoLado ? 1 : 0);
        SetRow(_pilulas, aoLado ? 0 : 1);
        SetValue(ResumoAoLadoDasAcoesKey, aoLado);
    }
}
