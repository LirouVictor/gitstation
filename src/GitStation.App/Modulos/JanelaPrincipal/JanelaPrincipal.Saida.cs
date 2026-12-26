using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GitStation.App.Localizacao;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Painel Saída: copiar, recolher, divisória e alturas.</summary>
public partial class JanelaPrincipal
{
    void CopiarTextoDaSaida(string texto)
    {
        try { Clipboard.SetText(texto); }
        catch (System.Runtime.InteropServices.ExternalException) { Notificar(Textos.Ler("Copiar"), Textos.Ler("CopiaAreaDeTransferenciaOcupada"), true); }
    }

    void AoClicarCabecalhoDaSaida(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && (Ancestral<ButtonBase>(origem) is not null || DentroDoSeletor(origem))) return;
        _modelo.Saida.Alternar();
    }

    void AoAlternarSaida(object sender, RoutedEventArgs e) => _modelo.Saida.Alternar();

    void AoArrastarDivisoria(object sender, DragDeltaEventArgs e) => _modelo.Saida.Arrastar(e.VerticalChange);

    void AoSoltarDivisoria(object sender, DragCompletedEventArgs e) => _modelo.Saida.ConcluirArrasto();

    void AoMudarSaida(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SaidaViewModel.AlturaDaGrade) or nameof(SaidaViewModel.AlturaDaSaida) or nameof(SaidaViewModel.Recolhida) or nameof(SaidaViewModel.EmFaixa)) AplicarAlturas();
    }

    void AplicarAlturas()
    {
        var saida = _modelo.Saida;
        AtualizarVisibilidadeDaAtividade();
        if (saida.AlturaDisponivel <= 0) return;
        LinhaDaGrade.Height = new GridLength(saida.AlturaDaGrade);
        LinhaDaSaida.Height = new GridLength(saida.AlturaDaSaida);
        MolduraDaSaida.Visibility = saida.Recolhida ? Visibility.Collapsed : Visibility.Visible;
        AplicarFaixaDaSaida(saida.EmFaixa && saida.Recolhida);
        BotaoSaida.Icone = saida.Recolhida ? SymbolRegular.ChevronUp24 : SymbolRegular.ChevronDown24;
        BotaoSaida.ToolTip = saida.Recolhida ? Textos.Ler("SaidaAbrir") : Textos.Ler("SaidaRecolher");
    }
}
