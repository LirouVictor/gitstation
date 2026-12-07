using GitStation.App.Controles;

namespace GitStation.App.Modulos.Instalacoes;

public sealed record PedidoDeAtualizacao(string? Versao = null);

public partial class JanelaSobre : JanelaBase, IJanelaComParametro
{
    public const string Id = "app.sobre";

    public JanelaSobre(ContextoDeJanela contexto, SobreViewModel modelo) : base(contexto)
    {
        Modelo = modelo;
        DataContext = modelo;
        FechaComEsc = true;
        InitializeComponent();
    }

    public SobreViewModel Modelo { get; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeAtualizacao pedido) return;
        (pedido.Versao is { } versao ? Modelo.InstalarVersaoAsync(versao) : Modelo.VerificarAsync()).SemEsperar();
    }

    protected override bool PodeFechar() => Modelo.IndicePainel != 1;
}
