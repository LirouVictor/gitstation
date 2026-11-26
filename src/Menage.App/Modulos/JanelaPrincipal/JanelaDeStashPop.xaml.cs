using System.Windows;
using Menage.App.Controles;
using Menage.Core.Operacoes.Stash;

namespace Menage.App.Modulos.JanelaPrincipal;

public sealed class LinhaDeStashPop(EntradaDeStash origem)
{
    public EntradaDeStash Entrada { get; } = origem;

    public bool Marcado { get; set; }

    public string Texto => $"{Entrada.Projeto.Nome} · {Entrada.Mensagem} ({Entrada.Data})";
}

public partial class JanelaDeStashPop : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    List<LinhaDeStashPop> _linhas = [];
    readonly StashPopEmLote _stash;
    bool _manter;
    int _leitura;

    public JanelaDeStashPop(ContextoDeJanela contexto, StashPopEmLote stash) : base(contexto)
    {
        _stash = stash;
        InitializeComponent();
        Closed += (_, _) => _leitura++;
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeStashPop pedido) return;
        _manter = pedido.Manter;
        Title = _manter ? "Stashes · aplicar e manter" : "Stashes · aplicar e remover";
        Confirmar.Content = _manter ? "Aplicar e manter" : "Aplicar e remover";
        _linhas = [.. pedido.Entradas.Select(e => new LinhaDeStashPop(e))];
        Lista.ItemsSource = _linhas;
        Lista.SelectedIndex = _linhas.Count > 0 ? 0 : -1;
    }

    async void AoSelecionar(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var leitura = ++_leitura;
        Arquivos.ItemsSource = null;
        if (Lista.SelectedItem is not LinhaDeStashPop linha) return;
        EstadoDosArquivos.Text = "Carregando arquivos…";
        var resultado = await _stash.VerArquivosAsync(linha.Entrada);
        if (leitura != _leitura) return;
        EstadoDosArquivos.Text = resultado.EhOk ? $"Arquivos alterados ({resultado.Valor.Count})" : resultado.Erro.ToString();
        if (resultado.EhOk)
            Arquivos.ItemsSource = resultado.Valor.Select(a => $"{a.Descricao} · {a.Caminho}").ToArray();
    }

    void AoMarcar(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { DataContext: LinhaDeStashPop linha } atual) return;
        linha.Marcado = atual.IsChecked == true;
        if (linha.Marcado) Lista.SelectedItem = linha;
        Confirmar.IsEnabled = _linhas.Any(l => l.Marcado);
    }

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        var escolhidas = _linhas.Where(l => l.Marcado).Select(l => l.Entrada).ToList();
        if (escolhidas.Count == 0) return;
        Resultado = new OpcoesDeStashPop(escolhidas, _manter);
        Close();
    }
}
