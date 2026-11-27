using System.Windows;
using System.Windows.Controls;

namespace GitStation.App.Modulos.Diff;

/// <summary>Alterna a largura da coluna de arquivos sem sobrepor o editor.</summary>
public sealed class AnimadorLista(ColumnDefinition coluna, double recolhida, double expandida)
{
    public event Action<bool>? Terminou;

    public bool Expandida { get; private set; } = true;

    public void Alternar()
    {
        Expandida = !Expandida;
        coluna.Width = new GridLength(Expandida ? expandida : recolhida);
        Terminou?.Invoke(Expandida);
    }
}
