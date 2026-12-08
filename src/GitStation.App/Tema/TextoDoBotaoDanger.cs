using System.Windows;
using Wpf.Ui.Controls;

namespace GitStation.App.Tema;

/// <summary>
/// O WPF UI não define o texto do botão Danger: ele herda a cor comum dos botões (preta no tema claro) sobre o vermelho forte.
/// Aqui o estilo do botão do WPF UI ganha texto branco no Danger, como no botão primário. É montado em código porque, no
/// App.xaml, o BasedOn por StaticResource não acha o estilo do ControlsDictionary e cai no botão padrão do Windows.
/// </summary>
public static class TextoDoBotaoDanger
{
    public static void Aplicar(Application app)
    {
        if (app.TryFindResource(typeof(Button)) is not Style doWpfUi) return;
        var estilo = new Style(typeof(Button), doWpfUi);
        var danger = new Trigger { Property = Button.AppearanceProperty, Value = ControlAppearance.Danger };
        danger.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, new DynamicResourceExtension("TextFillColorLightPrimaryBrush")));
        danger.Setters.Add(new Setter(Button.PressedForegroundProperty, new DynamicResourceExtension("TextFillColorLightSecondaryBrush")));
        estilo.Triggers.Add(danger);
        app.Resources[typeof(Button)] = estilo;
    }
}
