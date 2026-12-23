using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GitStation.App.Controles;

public partial class FaixaDoLogo : UniformGrid
{
    public FaixaDoLogo()
    {
        InitializeComponent();
        byte tom = 72;
        var indice = 0;
        foreach (Rectangle parte in Children)
        {
            var cinza = new SolidColorBrush(Color.FromRgb(tom, tom, tom));
            parte.Style = LogoGitStation.Estilo(typeof(Rectangle), Shape.FillProperty, parte.Fill, cinza, LogoGitStation.FaixaCafe[indice++]);
            parte.ClearValue(Shape.FillProperty);
            tom += 32;
        }
    }
}
