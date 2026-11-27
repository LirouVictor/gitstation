using System.Windows;
using System.Windows.Controls;
using GitStation.Core.Interacao;
using Microsoft.Win32;

namespace GitStation.App.Modulos.Configuracoes;

public partial class PainelTransferencia : UserControl
{
    sealed record Opcao(string Nome)
    {
        public bool Marcada { get; set; } = true;
    }

    readonly TransferenciaDeConfiguracoes _transferencia;
    readonly IServicoDeDialogos _dialogos;
    readonly Opcao[] _opcoes = [.. TransferenciaDeConfiguracoes.Secoes.Select(nome => new Opcao(nome))];

    public PainelTransferencia(TransferenciaDeConfiguracoes transferencia, IServicoDeDialogos dialogos)
    {
        _transferencia = transferencia;
        _dialogos = dialogos;
        InitializeComponent();
        Secoes.ItemsSource = _opcoes;
        MostrarEstado();
    }

    string[] Marcadas() => [.. _opcoes.Where(o => o.Marcada).Select(o => o.Nome)];

    void AoExportar(object sender, RoutedEventArgs e)
    {
        var marcadas = Marcadas();
        if (marcadas.Length == 0)
        {
            MostrarEstado("Marque ao menos uma seção.");
            return;
        }
        var caixa = new SaveFileDialog
        {
            Filter = "Configurações do GitStation (*.json)|*.json",
            DefaultExt = ".json",
            FileName = "gitstation-configuracoes.json",
        };
        if (caixa.ShowDialog(Window.GetWindow(this)) != true) return;
        var resultado = _transferencia.Exportar(caixa.FileName, marcadas);
        MostrarEstado(resultado.EhOk ? $"Configurações exportadas para {caixa.FileName}." : resultado.Erro.ToString());
    }

    async void AoImportar(object sender, RoutedEventArgs e)
    {
        var marcadas = Marcadas();
        if (marcadas.Length == 0)
        {
            MostrarEstado("Marque ao menos uma seção.");
            return;
        }
        var caixa = new OpenFileDialog { Filter = "Configurações do GitStation (*.json)|*.json" };
        if (caixa.ShowDialog(Window.GetWindow(this)) != true) return;
        var pacote = TransferenciaDeConfiguracoes.Ler(caixa.FileName);
        if (!pacote.EhOk)
        {
            MostrarEstado(pacote.Erro.ToString());
            return;
        }
        var disponiveis = marcadas.Intersect(TransferenciaDeConfiguracoes.Disponiveis(pacote.Valor)).ToArray();
        if (disponiveis.Length == 0)
        {
            MostrarEstado("O arquivo não contém nenhuma das seções marcadas.");
            return;
        }
        var mensagem = "Ao reabrir o GitStation, as seções abaixo serão substituídas. O app guardará uma cópia das configurações anteriores.";
        if (_transferencia.TemPendente) mensagem += " Esta importação substituirá a que está pendente.";
        if (!await _dialogos.ConfirmarAsync(new Previa("Importar configurações?", mensagem, disponiveis))) return;
        var resultado = _transferencia.Agendar(pacote.Valor, disponiveis);
        MostrarEstado(resultado.EhOk ? null : resultado.Erro.ToString());
    }

    void AoCancelar(object sender, RoutedEventArgs e)
    {
        var resultado = _transferencia.CancelarPendente();
        MostrarEstado(resultado.EhOk ? "Importação cancelada." : resultado.Erro.ToString());
    }

    void MostrarEstado(string? mensagem = null)
    {
        var pendente = _transferencia.TemPendente;
        Cancelar.Visibility = pendente ? Visibility.Visible : Visibility.Collapsed;
        Estado.Text = mensagem ?? (pendente ? "Importação pendente. Feche e reabra o GitStation para aplicar." : "");
    }
}
