using System.Windows;
using GitStation.App.Controles;
using GitStation.Core.Operacoes.Checkout;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class JanelaDeCheckout : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public JanelaDeCheckout(ContextoDeJanela contexto) : base(contexto)
    {
        InitializeComponent();
        ContentRendered += (_, _) => Branch.Focus();
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeCheckout pedido) return;
        Branch.ItemsSource = pedido.Sugestoes;
        Resumo.Text = Textos.Formatar("CheckoutProjetosResumo", string.Join(", ", pedido.Projetos));
        Resumo.ToolTip = Resumo.Text;
        AvisoAlinhamento.Visibility = pedido.AlinhamentoAtivo ? Visibility.Visible : Visibility.Collapsed;
    }

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        if (Branch.Text.Trim().Length == 0) return;
        Resultado = new OpcoesDeCheckout(Branch.Text.Trim(), AutoStash.IsChecked == true);
        Close();
    }
}
