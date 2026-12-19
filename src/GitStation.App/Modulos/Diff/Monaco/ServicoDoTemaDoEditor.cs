using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;
using Wpf.Ui.Appearance;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// O tema e a fonte do editor em uso (Monaco do diff e do conflito, prévia do Explorador): o tema escolhido na Personalização
/// montado sobre o tema do app. Avisa quando a escolha muda (tema, fonte, tamanho, ligaduras) e, para os temas que seguem
/// o app, quando o tema do app muda (claro/escuro, família, cor de destaque).
/// </summary>
public sealed class ServicoDoTemaDoEditor
{
    readonly IPreferenciasDeAparencia _preferencias;
    readonly IServicoDeTema _tema;
    (string? Tema, FonteDoEditor Fonte) _escolhido;

    public ServicoDoTemaDoEditor(IPreferenciasDeAparencia preferencias, IServicoDeTema tema, IMessenger mensageiro)
    {
        (_preferencias, _tema) = (preferencias, tema);
        _escolhido = Escolha(preferencias.Valor);
        preferencias.Alterado += AoAlterarPreferencias;
        mensageiro.Register<ServicoDoTemaDoEditor, TemaMudou>(this, static (r, _) => r.AoMudarTemaDoApp());
    }

    /// <summary>O tema ou a fonte mudou. Vem na thread de quem mudou (a da interface).</summary>
    public event Action? Mudou;

    public TemaDoEditor Escolhido => TemasDoEditor.Buscar(_preferencias.Valor.TemaDoEditor);

    public PaletaDoEditor Paleta() => Escolhido.Paleta(_tema.Atual);

    internal static PaletaDoEditor PaletaPadrao()
    {
        var claro = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light;
        var app = new CatalogoDeTemas().BuscarOuPadrao(claro ? CatalogoDeTemas.IdClaro : CatalogoDeTemas.IdEscuro);
        return TemasDoEditor.Buscar(null).Paleta(app);
    }

    public TemaMonaco Atual() => MontadorDoTemaMonaco.Montar(Paleta());

    public FonteDoEditor Fonte => FonteDoEditor.De(_preferencias.Valor);

    static (string?, FonteDoEditor) Escolha(PreferenciasDeAparencia p) => (p.TemaDoEditor, FonteDoEditor.De(p));

    void AoAlterarPreferencias(PreferenciasDeAparencia p)
    {
        if (Escolha(p) == _escolhido) return;
        _escolhido = Escolha(p);
        Mudou?.Invoke();
    }

    void AoMudarTemaDoApp()
    {
        if (Escolhido.SegueOApp) Mudou?.Invoke();
    }
}
