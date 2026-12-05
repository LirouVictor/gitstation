using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace GitStation.App.Controles;

/// <summary>
/// Linha, cartão ou ícone clicável (o clique vem pelo <c>MouseLeftButtonUp</c>): entra no Tab com Enter e Espaço
/// (<see cref="AcessoPorTeclado"/>) e aparece na UI Automation como botão com o <c>AutomationProperties.Name</c> do XAML,
/// acionável por Invoke. Um <see cref="Border"/> comum não tem par de automação: o leitor de tela só via a janela.
/// </summary>
public sealed class ItemClicavel : Border
{
    public ItemClicavel() => AcessoPorTeclado.SetAtivar(this, true);

    protected override AutomationPeer OnCreateAutomationPeer() => new ParDoItemClicavel(this);

    sealed class ParDoItemClicavel(ItemClicavel dono) : FrameworkElementAutomationPeer(dono), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(ItemClicavel);

        // Sem isso o par fica fora da visão de controles da UI Automation (a que leitores de tela e o Inspect percorrem).
        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        // A lateral cheia e o trilho ficam sobrepostos; o que está escondido perde o clique (IsHitTestVisible, que o filho herda
        // do pai). Fora da tela para a UI Automation, o leitor de tela não lê os grupos duas vezes.
        protected override bool IsOffscreenCore() => !dono.IsHitTestVisible || base.IsOffscreenCore();

        public override object GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            // Como o ButtonAutomationPeer: aciona depois, para a chamada da UI Automation não esperar a ação.
            dono.Dispatcher.BeginInvoke(() => AcessoPorTeclado.Acionar(dono));
        }
    }
}
