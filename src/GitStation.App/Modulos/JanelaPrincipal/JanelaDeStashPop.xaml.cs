using GitStation.App.Localizacao;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Stash;
using GitStation.Core.Projetos;

namespace GitStation.App.Modulos.JanelaPrincipal;

public sealed class LinhaDeStashPop(EntradaDeStash origem)
{
    public EntradaDeStash Entrada { get; } = origem;

    public bool Marcado { get; set; }

}

public partial class JanelaDeStashPop : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    List<LinhaDeStashPop> _linhas = [];
    IReadOnlyList<LinhaDeStashPop> _visiveis = [];
    readonly StashPopEmLote _stash;
    readonly JanelaDiff.Fabrica _diff;
    readonly LeituraDePrevia _leitura = new();
    bool _manter;
    bool _excluindo;
    bool _atualizando;
    IReadOnlyList<Projeto> _projetos = [];

    public JanelaDeStashPop(ContextoDeJanela contexto, StashPopEmLote stash, JanelaDiff.Fabrica diff) : base(contexto)
    {
        _stash = stash;
        _diff = diff;
        InitializeComponent();
        Closed += (_, _) => _leitura.Cancelar();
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
        _ = _diff.AbrirAsync(new(stash.Projeto.Caminho, arquivo.Caminho, new(stash.Hash, Stash: true)), this, modal: true);
    }

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeStashPop pedido) return;
        _manter = pedido.Manter;
        _projetos = pedido.Projetos;
        Title = _manter ? Textos.Ler("StashesAplicarManter") : Textos.Ler("StashesAplicarRemover");
        Instrucao.Text = _manter
            ? "Clique na linha para ver os arquivos. Marque as caixas dos stashes que deseja aplicar e manter."
            : "Clique na linha para ver os arquivos. Marque as caixas dos stashes que deseja aplicar e remover.";
        Confirmar.Content = _manter ? "Aplicar e manter marcados" : "Aplicar e remover marcados";
        AplicarSelecionado.ToolTip = _manter ? "Aplica e mantém o stash selecionado." : "Aplica e remove o stash selecionado.";
        Exibir(pedido.Entradas);
    }

    void Exibir(IReadOnlyList<EntradaDeStash> entradas)
    {
        _linhas = AtualizarLinhas(_linhas, entradas);
        AtualizarExibicao();
    }

    void AoBuscar(object sender, TextChangedEventArgs e) => AtualizarExibicao();

    void AoOrdenar(object sender, SelectionChangedEventArgs e) => AtualizarExibicao();

    void AtualizarExibicao()
    {
        if (Lista is null) return;
        var selecionada = (Lista.SelectedItem as LinhaDeStashPop)?.Entrada;
        var visiveis = FiltrarEOrdenar(_linhas, Busca.Text, Ordem.SelectedIndex == 1);
        _visiveis = visiveis;
        Lista.ItemsSource = visiveis;
        Lista.SelectedItem = visiveis.Find(l => selecionada is not null && Chave(l.Entrada) == Chave(selecionada))
            ?? visiveis.FirstOrDefault();
        TituloDosStashes.Text = visiveis.Count == _linhas.Count
            ? Textos.Formatar("StashesTotal", _linhas.Count)
            : Textos.Formatar("StashesFiltrados", visiveis.Count, _linhas.Count);
        if (visiveis.Count == 0)
            EstadoDosArquivos.Text = Textos.Ler(_linhas.Count == 0 ? "StashesListaVazia" : "StashesBuscaVazia");
        AtualizarMarcacao();
    }

    internal static List<LinhaDeStashPop> FiltrarEOrdenar(IEnumerable<LinhaDeStashPop> linhas, string busca, bool maisAntigosPrimeiro)
    {
        var termo = BuscaDeComandos.Normalizar(busca.Trim());
        var filtradas = linhas.Where(l => termo.Length == 0 || Corresponde(l.Entrada, termo));
        // A lista do Git chega do mais antigo para o mais novo. Preserve essa ordem nos empates de data.
        return maisAntigosPrimeiro
            ? [.. filtradas.OrderBy(l => l.Entrada.InstanteUnix ?? long.MaxValue)]
            : [.. filtradas.Reverse().OrderByDescending(l => l.Entrada.InstanteUnix ?? long.MinValue)];
    }

    static bool Corresponde(EntradaDeStash entrada, string termo) =>
        BuscaDeComandos.Normalizar(entrada.Mensagem).Contains(termo, StringComparison.Ordinal)
        || BuscaDeComandos.Normalizar(entrada.Projeto.Nome).Contains(termo, StringComparison.Ordinal)
        || entrada.Ref.Contains(termo, StringComparison.OrdinalIgnoreCase)
        || entrada.Hash.Contains(termo, StringComparison.OrdinalIgnoreCase);

    internal static List<LinhaDeStashPop> AtualizarLinhas(IEnumerable<LinhaDeStashPop> atuais, IEnumerable<EntradaDeStash> novas)
    {
        var marcadas = atuais.Where(l => l.Marcado).Select(l => Chave(l.Entrada)).ToHashSet();
        return novas.Select(e => new LinhaDeStashPop(e) { Marcado = marcadas.Contains(Chave(e)) }).ToList();
    }

    static (string Caminho, string Hash) Chave(EntradaDeStash entrada) => (entrada.Projeto.Caminho, entrada.Hash);

    async void AoAtualizar(object sender, RoutedEventArgs e)
    {
        if (_atualizando || _excluindo) return;
        _atualizando = true;
        AtualizarMarcacao();
        try
        {
            var resultado = await _stash.AtualizarListaAsync(_projetos);
            if (resultado.EhOk) Exibir(resultado.Valor);
            else await new DialogosDiff(this).MostrarErroAsync(resultado.Erro);
        }
        finally
        {
            _atualizando = false;
            AtualizarMarcacao();
        }
    }

    async void AoSelecionar(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _leitura.Cancelar();
        AtualizarMarcacao();
        Arquivos.ItemsSource = null;
        if (Lista.SelectedItem is not LinhaDeStashPop linha)
        {
            EstadoDosArquivos.Text = "Selecione um stash";
            return;
        }
        EstadoDosArquivos.Text = "Carregando arquivos…";
        await _leitura.LerAsync(async cancelar =>
        {
            var resultado = await _stash.VerArquivosAsync(linha.Entrada, cancelar);
            if (cancelar.IsCancellationRequested) return;
            EstadoDosArquivos.Text = resultado.EhOk ? $"Arquivos alterados ({resultado.Valor.Count})" : resultado.Erro.ToString();
            if (resultado.EhOk) Arquivos.ItemsSource = resultado.Valor;
        });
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
        Confirmar.IsEnabled = PodeFechar() && total > 0;
        AplicarSelecionado.IsEnabled = PodeFechar() && Lista.SelectedItem is LinhaDeStashPop;
        Excluir.IsEnabled = PodeFechar() && Lista.SelectedItem is LinhaDeStashPop;
        Atualizar.IsEnabled = PodeFechar();
        var foraDoFiltro = total - _visiveis.Count(l => l.Marcado);
        Marcacao.Text = foraDoFiltro > 0
            ? Textos.Formatar("StashesMarcadosForaDaBusca", total, foraDoFiltro)
            : total == 1 ? Textos.Ler("StashesUmMarcado") : Textos.Formatar("StashesVariosMarcados", total);
    }

    protected override bool PodeFechar() => !_excluindo && !_atualizando;

    async void AoExcluir(object sender, RoutedEventArgs e)
    {
        if (!PodeFechar() || Lista.SelectedItem is not LinhaDeStashPop linha) return;
        _excluindo = true;
        AtualizarMarcacao();
        try
        {
            var dialogos = new DialogosDiff(this);
            var entrada = linha.Entrada;
            if (!await dialogos.ConfirmarAsync(new("Excluir stash?", $"Remover do projeto {entrada.Projeto.Nome} sem aplicar?\n\n{entrada.Mensagem}", []))) return;
            var resultado = await _stash.ExcluirAsync(entrada);
            if (!resultado.EhOk)
            {
                await dialogos.MostrarErroAsync(resultado.Erro);
                return;
            }
            Exibir([.. _linhas.Where(l => l != linha).Select(l => l.Entrada)]);
        }
        finally
        {
            _excluindo = false;
            AtualizarMarcacao();
        }
    }

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        var escolhidas = _linhas.Where(l => l.Marcado).Select(l => l.Entrada).ToList();
        if (escolhidas.Count == 0) return;
        Aplicar(escolhidas);
    }

    void AoAplicarSelecionado(object sender, RoutedEventArgs e)
    {
        if (Lista.SelectedItem is LinhaDeStashPop linha) Aplicar([linha.Entrada]);
    }

    void Aplicar(IReadOnlyList<EntradaDeStash> entradas)
    {
        if (!PodeFechar()) return;
        Resultado = new OpcoesDeStashPop(entradas, _manter);
        Close();
    }
}
