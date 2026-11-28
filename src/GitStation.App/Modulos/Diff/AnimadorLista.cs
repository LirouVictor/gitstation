using System.Windows;
using System.Windows.Controls;

namespace GitStation.App.Modulos.Diff;

/// <summary>Alterna a largura da coluna de arquivos sem sobrepor o editor.</summary>
public sealed class AnimadorLista(ColumnDefinition coluna, double recolhida, double expandida)
{
    public event Action<bool>? Terminou;

    public bool Expandida { get; private set; } = true;

    /// <summary>Largura da coluna aberta (a divisória muda); recolhida, vale na próxima vez que abrir.</summary>
    public double LarguraAberta
    {
        get => expandida;
        set
        {
            expandida = value;
            if (Expandida) coluna.Width = new GridLength(value);
        }
    }

    public void Alternar()
    {
        Expandida = !Expandida;
        coluna.Width = new GridLength(Expandida ? expandida : recolhida);
        Terminou?.Invoke(Expandida);
    }
}
