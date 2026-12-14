using System.Windows;
using System.Windows.Controls;
using GitStation.Core.Interacao;

namespace GitStation.App.Controles;

/// <summary>Selo, título, texto, sugestão e detalhes. O que vier nulo ou vazio some.</summary>
public partial class ConteudoDeMensagem : UserControl
{
    public ConteudoDeMensagem(TipoDeSelo tipo, string titulo, string? texto = null, string? sugestao = null, IReadOnlyList<string>? detalhes = null,
        OpcaoDaPrevia? opcao = null)
    {
        InitializeComponent();
        SeloDaMensagem.Tipo = tipo;
        Titulo.Text = titulo;
        Preencher(Texto, texto);
        Preencher(Sugestao, sugestao);
        Detalhes.ItemsSource = detalhes;
        Detalhes.Visibility = detalhes is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        if (opcao is null) return;
        OpcaoDaPrevia = opcao;
        Opcao.Content = opcao.Texto;
        Opcao.IsChecked = opcao.Marcada;
        Opcao.Visibility = Visibility.Visible;
        Opcao.Checked += (_, _) => MudarOpcao(true);
        Opcao.Unchecked += (_, _) => MudarOpcao(false);
    }

    internal OpcaoDaPrevia? OpcaoDaPrevia { get; }

    internal CheckBox CaixaDaOpcao => Opcao;

    /// <summary>Falso só com opção obrigatória desmarcada: aí não há o que confirmar.</summary>
    internal bool PodeConfirmar => OpcaoDaPrevia is not { Obrigatoria: true, Marcada: false };

    /// <summary>A caixa mudou: o diálogo reavalia o botão de confirmar quando a opção é obrigatória.</summary>
    internal event Action<bool>? OpcaoMudou;

    void MudarOpcao(bool marcada)
    {
        OpcaoDaPrevia!.Marcada = marcada;
        OpcaoMudou?.Invoke(marcada);
    }

    static void Preencher(TextBlock bloco, string? valor)
    {
        bloco.Text = valor;
        bloco.Visibility = string.IsNullOrWhiteSpace(valor) ? Visibility.Collapsed : Visibility.Visible;
    }
}
