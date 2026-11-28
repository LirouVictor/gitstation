using CommunityToolkit.Mvvm.Messaging;
using GitStation.App.Tema;
using GitStation.Core.Personalizacao;

namespace GitStation.App.Modulos.Diff.Monaco;

/// <summary>
/// O tema do Monaco em uso: o escolhido na Personalização montado sobre o tema do app. Avisa quando a escolha muda e,
/// para os temas que seguem o app, quando o tema do app muda (claro/escuro, família, cor de destaque).
/// </summary>
public sealed class ServicoDoTemaDoEditor
{
    readonly IPreferenciasDeAparencia _preferencias;
    readonly IServicoDeTema _tema;
    string? _escolhido;

    public ServicoDoTemaDoEditor(IPreferenciasDeAparencia preferencias, IServicoDeTema tema, IMessenger mensageiro)
    {
        (_preferencias, _tema) = (preferencias, tema);
        _escolhido = preferencias.Valor.TemaDoEditor;
        preferencias.Alterado += AoAlterarPreferencias;
        mensageiro.Register<ServicoDoTemaDoEditor, TemaMudou>(this, static (r, _) => r.AoMudarTemaDoApp());
    }

    /// <summary>O tema mudou. Vem na thread de quem mudou (a da interface).</summary>
    public event Action? Mudou;

    public TemaDoEditor Escolhido => TemasDoEditor.Buscar(_preferencias.Valor.TemaDoEditor);

    public TemaMonaco Atual() => MontadorDoTemaMonaco.Montar(Escolhido.Paleta(_tema.Atual));

    void AoAlterarPreferencias(PreferenciasDeAparencia p)
    {
        if (p.TemaDoEditor == _escolhido) return;
        _escolhido = p.TemaDoEditor;
        Mudou?.Invoke();
    }

    void AoMudarTemaDoApp()
    {
        if (Escolhido.SegueOApp) Mudou?.Invoke();
    }
}
