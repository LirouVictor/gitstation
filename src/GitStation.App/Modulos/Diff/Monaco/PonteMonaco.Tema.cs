using System.Windows.Media;
using GitStation.Core.Personalizacao;
using Wpf.Ui.Appearance;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>Tema e fonte do editor.</summary>
internal sealed partial class PonteMonaco
{
    // Sem o serviço, o claro/escuro do WPF UI decide; com ele, o serviço avisa (inclusive troca de família e de destaque).
    void AoMudarTema(ApplicationTheme tema, Color destaque)
    {
        if (TemaDoEditor is null) dono.Dispatcher.BeginInvoke(EnviarTema);
    }

    void AoMudarTemaDoEditor() => dono.Dispatcher.BeginInvoke(EnviarTema);

    void EnviarTema()
    {
        Enviar("tema", TemaDoEditor?.Atual() ?? TemaSemServico());
        Enviar("fonte", MensagemDeFonte(TemaDoEditor?.Fonte ?? FonteDoEditor.De(new PreferenciasDeAparencia())));
    }

    /// <summary>Família em CSS (cada nome entre aspas, alternativas e <c>monospace</c> no fim), tamanho e ligaduras.</summary>
    internal static object MensagemDeFonte(FonteDoEditor fonte) => new
    {
        familia = string.Join(", ", fonte.ComAlternativas().Select(f => $"'{f.Replace("'", "", StringComparison.Ordinal)}'").Append("monospace")),
        tamanho = fonte.Tamanho,
        ligaduras = fonte.Ligaduras,
        minimo = FonteDoEditor.TamanhoMinimo,
        maximo = FonteDoEditor.TamanhoMaximo,
    };

    static TemaMonaco TemaSemServico() => MontadorDoTemaMonaco.Montar(ServicoDoTemaDoEditor.PaletaPadrao());
}
