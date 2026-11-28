using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Wpf.Ui.Controls;

namespace GitStation.App.Controles;

/// <summary>
/// Barra de título integrada (<see cref="JanelaBase.TituloIntegrado"/>): a barra do WPF UI fica por cima do conteúdo e devolve
/// HTCAPTION ao Windows em toda a sua área, pela geometria e não pelo hit test do WPF. Sem esta correção, o campo de busca, os
/// botões e os itens clicáveis que caem na faixa da barra viravam área de arrastar. Aqui eles voltam a ser área cliente; o
/// resto da faixa continua movendo a janela (duplo clique maximiza, menu do sistema no botão direito).
/// </summary>
public static class ArrasteDoTitulo
{
    const int WmNcHitTest = 0x0084;
    const int HtClient = 1;

    public static void Ligar(TitleBar barra, FrameworkElement conteudo, Func<bool> ligado) =>
        barra.WndProcInvoked += (_, e) =>
        {
            if (e.Message != WmNcHitTest || !ligado() || !PontoInterativo(conteudo, e.LParam)) return;
            e.ReturnValue = HtClient;
            e.Handled = true;
        };

    static bool PontoInterativo(FrameworkElement conteudo, IntPtr lParam)
    {
        var valor = lParam.ToInt64();
        var tela = new Point((short)(valor & 0xFFFF), (short)((valor >> 16) & 0xFFFF));
        if (PresentationSource.FromVisual(conteudo) is null) return false;
        var local = conteudo.PointFromScreen(tela);
        return new Rect(conteudo.RenderSize).Contains(local) && EhInterativo(conteudo.InputHitTest(local) as DependencyObject);
    }

    /// <summary>Verdadeiro se o elemento, ou algum ancestral, recebe clique ou digitação (botão, campo, lista, item clicável).</summary>
    public static bool EhInterativo(DependencyObject? elemento)
    {
        for (var atual = elemento; atual is not null && atual is not Window; atual = Pai(atual))
        {
            if (atual is ButtonBase or TextBoxBase or System.Windows.Controls.PasswordBox or Selector or Thumb or ScrollBar or Slider) return true;
            if (AcessoPorTeclado.GetAtivar(atual)) return true;
        }

        return false;
    }

    static DependencyObject? Pai(DependencyObject d) =>
        d is Visual or Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
}
