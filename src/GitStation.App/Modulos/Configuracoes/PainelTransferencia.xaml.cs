using GitStation.App.Localizacao;
using System.Windows;
using System.Windows.Controls;
using GitStation.Core.Interacao;
using Microsoft.Win32;

namespace GitStation.App.Modulos.Configuracoes;

public partial class PainelTransferencia : UserControl
{
    sealed record Opcao(string Nome, string Rotulo)
    {
        public bool Marcada { get; set; } = true;
    }

    readonly TransferenciaDeConfiguracoes _transferencia;
    readonly IServicoDeDialogos _dialogos;
    readonly Opcao[] _opcoes = [.. TransferenciaDeConfiguracoes.Secoes.Select(nome => new Opcao(nome, NomeDaSecao(nome)))];

    static string NomeDaSecao(string nome) => nome switch
    {
        TransferenciaDeConfiguracoes.Projetos => Textos.Ler("TransferenciaSecaoProjetos"),
        TransferenciaDeConfiguracoes.Git => Textos.Ler("TransferenciaSecaoGit"),
        TransferenciaDeConfiguracoes.Protecao => Textos.Ler("TransferenciaSecaoProtecao"),
        TransferenciaDeConfiguracoes.Aparencia => Textos.Ler("TransferenciaSecaoAparencia"),
        TransferenciaDeConfiguracoes.Janela => Textos.Ler("TransferenciaSecaoJanela"),
        _ => nome,
    };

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
            MostrarEstado(Textos.Ler("TransferenciaMarcarAoMenosUmaSecao"));
            return;
        }
        var caixa = new SaveFileDialog
        {
            Filter = Textos.Ler("TransferenciaFiltroArquivo"),
            DefaultExt = ".json",
            FileName = "gitstation-configuracoes.json",
        };
        if (caixa.ShowDialog(Window.GetWindow(this)) != true) return;
        var resultado = _transferencia.Exportar(caixa.FileName, marcadas);
        MostrarEstado(resultado.EhOk ? Textos.Formatar("TransferenciaExportada", caixa.FileName) : resultado.Erro.ToString());
    }

    async void AoImportar(object sender, RoutedEventArgs e)
    {
        var marcadas = Marcadas();
        if (marcadas.Length == 0)
        {
            MostrarEstado(Textos.Ler("TransferenciaMarcarAoMenosUmaSecao"));
            return;
        }
        var caixa = new OpenFileDialog { Filter = Textos.Ler("TransferenciaFiltroArquivo") };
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
            MostrarEstado(Textos.Ler("TransferenciaArquivoSemSecoesMarcadas"));
            return;
        }
        var mensagem = Textos.Ler("TransferenciaImportacaoSubstituiSecoes");
        if (_transferencia.TemPendente) mensagem += Textos.Ler("TransferenciaSubstituirImportacaoPendente");
        if (!await _dialogos.ConfirmarAsync(new Previa(Textos.Ler("TransferenciaConfirmarImportacao"), mensagem, [.. disponiveis.Select(NomeDaSecao)]))) return;
        var resultado = _transferencia.Agendar(pacote.Valor, disponiveis);
        MostrarEstado(resultado.EhOk ? null : resultado.Erro.ToString());
    }

    void AoCancelar(object sender, RoutedEventArgs e)
    {
        var resultado = _transferencia.CancelarPendente();
        MostrarEstado(resultado.EhOk ? Textos.Ler("TransferenciaImportacaoCancelada") : resultado.Erro.ToString());
    }

    void MostrarEstado(string? mensagem = null)
    {
        var pendente = _transferencia.TemPendente;
        Cancelar.Visibility = pendente ? Visibility.Visible : Visibility.Collapsed;
        Estado.Text = mensagem ?? (pendente ? Textos.Ler("TransferenciaImportacaoPendente") : "");
    }
}
