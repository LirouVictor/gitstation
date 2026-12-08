using System.Windows;
using GitStation.App.Localizacao;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.RebaseInterativo;

/// <summary>"Ampliar diff": recolhe a lista do plano e o "Como fica" para o diff ocupar a largura da janela.</summary>
public partial class JanelaRebaseInterativo
{
    static readonly GridLength LarguraDaLista = new(440);
    static readonly GridLength LarguraDoComoFica = new(236);

    internal bool DiffAmpliado => ColunaDaLista.Width.Value == 0;

    void AoAmpliarDiff(object sender, RoutedEventArgs e) => DefinirDiffAmpliado(!DiffAmpliado);

    internal void DefinirDiffAmpliado(bool ampliar)
    {
        ColunaDaLista.Width = ampliar ? new GridLength(0) : LarguraDaLista;
        ColunaComoFica.Width = ampliar ? new GridLength(0) : LarguraDoComoFica;
        // As colunas recolhidas somem também do Tab: nada escondido recebe foco.
        foreach (var painel in new UIElement[] { PainelDaLista, PainelComoFica, PainelDaExecucao })
            painel.IsEnabled = !ampliar;
        AmpliarDiff.Texto = Textos.Ler(ampliar ? "RebaseMostrarPlano" : "RebaseAmpliarDiff");
        AmpliarDiff.ToolTip = Textos.Ler(ampliar ? "RebaseMostrarPlanoDica" : "RebaseAmpliarDiffDica");
        AmpliarDiff.Icone = ampliar ? SymbolRegular.ArrowMinimize24 : SymbolRegular.ArrowMaximize24;
    }
}
