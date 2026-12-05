using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;
using GitStation.App.Controles;

namespace GitStation.App.Tests;

/// <summary>Itens clicáveis da lateral: botão com nome na UI Automation, acionável por Invoke, no Tab e com o foco do design system.</summary>
public class ItemClicavelTests
{
    [Fact]
    public void Aparece_como_botao_com_o_nome_do_XAML_e_aciona_por_Invoke()
    {
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var item = new ItemClicavel();
            AutomationProperties.SetName(item, "WEB");
            var cliques = 0;
            item.MouseLeftButtonUp += (_, _) => cliques++;

            var par = UIElementAutomationPeer.CreatePeerForElement(item);
            par.GetAutomationControlType().Should().Be(AutomationControlType.Button);
            par.GetName().Should().Be("WEB");
            par.IsControlElement().Should().BeTrue();
            item.Focusable.Should().BeTrue();
            AcessoPorTeclado.GetAtivar(item).Should().BeTrue();

            par.GetPattern(PatternInterface.Invoke).Should().BeAssignableTo<IInvokeProvider>().Subject.Invoke();
            await item.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

            cliques.Should().Be(1);
        });
    }

    [Fact]
    public void Desabilitado_recusa_o_Invoke()
    {
        WpfDeTeste.Executar(() =>
        {
            var item = new ItemClicavel { IsEnabled = false };
            var invocar = (IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(item).GetPattern(PatternInterface.Invoke);

            invocar.Invoking(i => i.Invoke()).Should().Throw<ElementNotEnabledException>();
        });
    }
}
