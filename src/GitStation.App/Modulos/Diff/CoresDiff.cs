using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace GitStation.App.Modulos.Diff;

/// <summary>
/// Cores de estado (novo, excluído, alterado, renomeado) da lista de arquivos, lidas dos tokens do tema atual: acompanham
/// claro/escuro e qualquer paleta.
/// </summary>
public sealed class CoresDiff
{
    /// <param name="dono">Só escuta o tema enquanto o dono está na tela: o evento é estático e prenderia a janela na memória.</param>
    public CoresDiff(FrameworkElement dono)
    {
        Ler();
        dono.Loaded += (_, _) => ApplicationThemeManager.Changed += AoMudarTema;
        dono.Unloaded += (_, _) => ApplicationThemeManager.Changed -= AoMudarTema;
    }

    public event Action? Mudou;

    public Color Sucesso { get; private set; }

    public Color Perigo { get; private set; }

    public Color Ambar { get; private set; }

    public Color Destaque { get; private set; }

    readonly Dictionary<Color, Brush> _pinceis = [];

    /// <summary>Pincel sólido de uma cor do tema, guardado para não criar um por linha a cada quadro.</summary>
    public Brush Pincel(Color cor)
    {
        if (_pinceis.TryGetValue(cor, out var pronto)) return pronto;
        return _pinceis[cor] = Solido(cor);
    }

    internal static Color Token(string chave, Color padrao) => Application.Current?.TryFindResource(chave) switch
    {
        SolidColorBrush b => b.Color,
        Color c => c,
        _ => padrao,
    };

    static SolidColorBrush Solido(Color cor)
    {
        var pincel = new SolidColorBrush(cor);
        pincel.Freeze();
        return pincel;
    }

    void AoMudarTema(ApplicationTheme tema, Color destaque)
    {
        Ler();
        Mudou?.Invoke();
    }

    void Ler()
    {
        _pinceis.Clear();
        Sucesso = Opaco(Token("SystemFillColorSuccessBrush", Colors.Green));
        Perigo = Opaco(Token("SystemFillColorCriticalBrush", Colors.Red));
        Ambar = Opaco(Token("SystemFillColorCautionBrush", Colors.Orange));
        Destaque = Opaco(Token("SystemAccentColorPrimary", Colors.DodgerBlue));
    }

    static Color Opaco(Color c) => Color.FromRgb(c.R, c.G, c.B);
}
