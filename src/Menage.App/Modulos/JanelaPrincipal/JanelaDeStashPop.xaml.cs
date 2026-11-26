using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Menage.App.Controles;
using Menage.App.Modulos.Diff;
using Menage.Core.Diff;
using Menage.Core.Operacoes.Stash;

namespace Menage.App.Modulos.JanelaPrincipal;

public sealed class LinhaDeStashPop(EntradaDeStash origem)
{
    public EntradaDeStash Entrada { get; } = origem;

    public bool Marcado { get; set; }

}

public partial class JanelaDeStashPop : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    List<LinhaDeStashPop> _linhas = [];
    readonly StashPopEmLote _stash;
    readonly JanelaDiff.Fabrica _diff;
    bool _manter;
    int _leitura;

    public JanelaDeStashPop(ContextoDeJanela contexto, StashPopEmLote stash, JanelaDiff.Fabrica diff) : base(contexto)
    {
        _stash = stash;
        _diff = diff;
        InitializeComponent();
        Closed += (_, _) => _leitura++;
    }

    void AoSelecionarArquivo(object sender, SelectionChangedEventArgs e) => VerDiff.IsEnabled = Arquivos.SelectedItem is ArquivoAlterado;

    void AoVerDiff(object sender, RoutedEventArgs e) => AbrirDiff();

    void AoDuploCliqueArquivo(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(Arquivos, origem) is ListBoxItem)
            AbrirDiff();
    }

    void AoTeclaNoArquivo(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        AbrirDiff();
        e.Handled = true;
    }

    void AbrirDiff()
    {
        if (Lista.SelectedItem is not LinhaDeStashPop linha || Arquivos.SelectedItem is not ArquivoAlterado arquivo) return;
        var stash = linha.Entrada;
        var janela = _diff.CriarDiffDeArquivo(stash.Projeto.Caminho, new(stash.Hash, Stash: true), arquivo.Caminho);
        ServicoDeJanelas.CentralizarNaDona(janela, this);
        janela.ShowDialog();
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeStashPop pedido) return;
        _manter = pedido.Manter;
        Title = _manter ? "Stashes · aplicar e manter" : "Stashes · aplicar e remover";
        Instrucao.Text = _manter
            ? "Selecione um stash para ver os arquivos. Marque os que deseja aplicar mantendo uma cópia no stash."
            : "Selecione um stash para ver os arquivos. As entradas aplicadas com sucesso serão removidas.";
        Confirmar.Content = _manter ? "Aplicar e manter" : "Aplicar e remover";
        _linhas = [.. pedido.Entradas.Select(e => new LinhaDeStashPop(e))];
        TituloDosStashes.Text = $"Stashes ({_linhas.Count})";
        AtualizarMarcacao();
        Lista.ItemsSource = _linhas;
        Lista.SelectedIndex = _linhas.Count > 0 ? 0 : -1;
    }

    async void AoSelecionar(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var leitura = ++_leitura;
        Arquivos.ItemsSource = null;
        if (Lista.SelectedItem is not LinhaDeStashPop linha)
        {
            EstadoDosArquivos.Text = "Selecione um stash";
            return;
        }
        EstadoDosArquivos.Text = "Carregando arquivos…";
        var resultado = await _stash.VerArquivosAsync(linha.Entrada);
        if (leitura != _leitura) return;
        EstadoDosArquivos.Text = resultado.EhOk ? $"Arquivos alterados ({resultado.Valor.Count})" : resultado.Erro.ToString();
        if (resultado.EhOk) Arquivos.ItemsSource = resultado.Valor;
    }

    void AoMarcar(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.CheckBox { DataContext: LinhaDeStashPop linha } atual) return;
        linha.Marcado = atual.IsChecked == true;
        if (linha.Marcado) Lista.SelectedItem = linha;
        AtualizarMarcacao();
    }

    void AtualizarMarcacao()
    {
        var total = _linhas.Count(l => l.Marcado);
        Confirmar.IsEnabled = total > 0;
        Marcacao.Text = total == 1 ? "1 stash marcado" : $"{total} stashes marcados";
    }

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        var escolhidas = _linhas.Where(l => l.Marcado).Select(l => l.Entrada).ToList();
        if (escolhidas.Count == 0) return;
        Resultado = new OpcoesDeStashPop(escolhidas, _manter);
        Close();
    }
}
