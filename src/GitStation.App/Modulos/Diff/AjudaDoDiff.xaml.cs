using System.Windows;
using System.Windows.Controls;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Modulos.Diff;

public partial class AjudaDoDiff : UserControl
{
    public AjudaDoDiff() => InitializeComponent();

    public bool DoConflito { get; set; }

    internal ServicoDoTemaDoEditor? TemaDoEditor { get; set; }

    internal string ChaveDasAcoes => DoConflito ? "ConflitoAjudaAcoes" : "DiffAjudaAcoes";

    async void AoAbrirTopico(object sender, RoutedEventArgs e)
    {
        var item = (MenuItem)sender;
        var dialogos = new DialogosDiff(Window.GetWindow(this));
        var titulo = (string)item.Header;
        if (item == Cores)
        {
            var tema = TemaDoEditor?.Escolhido ?? TemasDoEditor.Buscar(null);
            var paleta = TemaDoEditor?.Paleta() ?? ServicoDoTemaDoEditor.PaletaPadrao();
            await dialogos.InformarConteudoAsync(titulo, LegendaDoDiff.Montar(DoConflito, tema.Nome, paleta));
            return;
        }
        await dialogos.InformarAsync(titulo, Textos.Ler(ChaveDasAcoes));
    }
}
