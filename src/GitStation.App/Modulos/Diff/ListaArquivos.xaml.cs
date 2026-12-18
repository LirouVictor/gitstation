using GitStation.App.Localizacao;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitStation.Core.Diff;
using Wpf.Ui.Controls;

namespace GitStation.App.Modulos.Diff;

/// <summary>Item da lista: etiqueta com a letra do tipo (na cor do tipo), nome e pasta.</summary>
/// <remarks>Igualdade por referência: marcar a caixa muda <see cref="Marcado"/>, e um hash que muda
/// com o item já na lista faz o ListBox perder a seleção (o diff ficava preso no primeiro arquivo).</remarks>
public sealed record ItemArquivo(ArquivoAlterado Arquivo, Brush CorLetra, Brush FundoLetra)
{
    public bool Equals(ItemArquivo? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public bool Marcado { get; set; }
    public string Nome => Arquivo.Nome;

    public string Pasta => Arquivo.Pasta.Length > 0 ? Arquivo.Pasta : Textos.Ler("DiffRaiz");

    public string Letra => Arquivo.Letra.ToString();

    public string Iniciais => IniciaisDeArquivo.De(Arquivo.Caminho);

    public string Descricao => char.ToUpperInvariant(Arquivo.Descricao[0]) + Arquivo.Descricao[1..];

    public string AcaoLocal => Arquivo.Tipo == TipoAlteracao.Novo
        ? Textos.Ler("DiffExcluirArquivoNovo")
        : Textos.Ler("DiffDescartarArquivo");

    public string LocalDaAlteracao => Arquivo.LocalDaAlteracao;

    public string Dica => $"{Arquivo.Caminho}   ({Arquivo.Descricao})";
}

public partial class ListaArquivos : UserControl
{
    readonly CoresDiff _cores;
    List<ItemArquivo> _itens = [];
    ItemArquivo? _selecionado;

    public ListaArquivos()
    {
        _cores = new(this);
        InitializeComponent();
        AoMudarEstado(true);
    }

    public event Action<ArquivoAlterado>? Escolheu;

    public event Action? PediuAtualizar;

    public event Action<ArquivoAlterado>? PediuDescartar;
    public event Action<ArquivoAlterado>? PediuExportarConflito;

    public event Action? MarcacaoMudou;

    public event Action? PediuRecolher;

    public ArquivoAlterado? Selecionado => _selecionado?.Arquivo;

    internal void NavegarArquivo(int passo)
    {
        if (Lista.Items.Count == 0) return;
        Lista.SelectedIndex = Math.Clamp(Lista.SelectedIndex + passo, 0, Lista.Items.Count - 1);
        Lista.ScrollIntoView(Lista.SelectedItem);
    }

    public int Total => _itens.Count;

    public static readonly DependencyProperty PermiteDescartarProperty = DependencyProperty.Register(
        nameof(PermiteDescartar), typeof(bool), typeof(ListaArquivos), new PropertyMetadata(false));

    public bool PermiteDescartar
    {
        get => (bool)GetValue(PermiteDescartarProperty);
        set => SetValue(PermiteDescartarProperty, value);
    }

    public IReadOnlyList<ArquivoAlterado> Marcados => [.. _itens.Where(i => i.Marcado).Select(i => i.Arquivo)];

    public bool TemArquivosNovos => _itens.Any(i => i.Arquivo.Tipo == TipoAlteracao.Novo);

    public bool TodosMarcados => _itens.Count > 0 && _itens.All(i => i.Marcado);

    public void MarcarArquivosNovos() => Marcar(i => i.Marcado || i.Arquivo.Tipo == TipoAlteracao.Novo);

    /// <summary>Marca todos os arquivos da lista, ou desmarca todos se já estavam todos marcados.</summary>
    public void AlternarTodos()
    {
        var marcar = !TodosMarcados;
        Marcar(_ => marcar);
    }

    void Marcar(Func<ItemArquivo, bool> marcado)
    {
        var atual = _selecionado;
        _itens = _itens.Select(i => i with { Marcado = marcado(i) }).ToList();
        _selecionado = _itens.Find(i => i.Arquivo == atual?.Arquivo);
        AtualizarListaVisivel();
        MarcacaoMudou?.Invoke();
    }

    void AoAbrirMenu(object sender, ContextMenuEventArgs e)
    {
        if ((!PermiteDescartar && PediuExportarConflito is null) || e.OriginalSource is not DependencyObject origem) return;
        var linha = ItemsControl.ContainerFromElement(Lista, origem) as ListBoxItem;
        if (linha is null && e.CursorLeft < 0)
            linha = Lista.ItemContainerGenerator.ContainerFromItem(Lista.SelectedItem) as ListBoxItem;
        if (linha?.DataContext is not ItemArquivo item) return;

        e.Handled = true;
        var menu = CriarMenu(item);
        menu.PlacementTarget = linha;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    internal ContextMenu CriarMenu(ItemArquivo item)
    {
        var menu = new ContextMenu();
        if (PermiteDescartar) menu.Items.Add(CriarAcaoLocal(item, arquivo => PediuDescartar?.Invoke(arquivo)));
        if (PediuExportarConflito is { } exportar)
        {
            var acao = new System.Windows.Controls.MenuItem { Header = Textos.Ler("ConflitoExportarArquivo") };
            acao.Click += (_, _) => exportar(item.Arquivo);
            menu.Items.Add(acao);
        }
        return menu;
    }

    /// <summary>Mostra os arquivos e mantém o escolhido, se ele ainda estiver na lista.</summary>
    public void Definir(IReadOnlyList<ArquivoAlterado> arquivos, string? manter = null)
    {
        var antes = manter ?? Selecionado?.Caminho;
        var marcados = Marcados.ToHashSet();
        _itens = arquivos.Select(Item).ToList();
        foreach (var item in _itens) item.Marcado = marcados.Contains(item.Arquivo);
        _selecionado = _itens.Find(i => string.Equals(i.Arquivo.Caminho, antes, StringComparison.OrdinalIgnoreCase)) ?? _itens.FirstOrDefault();
        AtualizarListaVisivel();
        if (Selecionado is { } a) Escolheu?.Invoke(a);
        MarcacaoMudou?.Invoke();
    }

    /// <summary>Escolhe pelo caminho, como um clique na lista.</summary>
    public void Selecionar(string caminho)
    {
        var item = _itens.Find(i => i.Arquivo.Caminho == caminho);
        if (item is not null && !Lista.Items.Contains(item))
            Busca.Clear();

        Lista.SelectedItem = item;
    }

    /// <summary>Volta a seleção sem avisar ninguém (o usuário desistiu de trocar de arquivo).</summary>
    public void VoltarPara(string? caminho)
    {
        Lista.SelectionChanged -= AoSelecionar;
        _selecionado = _itens.Find(i => i.Arquivo.Caminho == caminho);
        Lista.SelectedItem = _selecionado;
        Lista.SelectionChanged += AoSelecionar;
    }

    public void AoMudarEstado(bool expandida)
    {
        var detalhes = expandida ? Visibility.Visible : Visibility.Collapsed;
        Lista.Tag = Titulo.Visibility = BotaoAtualizar.Visibility = Busca.Visibility = detalhes;
        AtualizarListaVisivel();
        BotaoRecolher.Icon = new SymbolIcon { Symbol = expandida ? SymbolRegular.PanelLeftContract24 : SymbolRegular.PanelLeftExpand24 };
    }

    void AoBuscar(object sender, TextChangedEventArgs e)
    {
        if (Lista is not null)
            AtualizarListaVisivel();
    }

    void AtualizarListaVisivel()
    {
        var termo = Busca.Visibility == Visibility.Visible ? Busca.Text.Trim() : "";
        var visiveis = termo.Length == 0
            ? _itens
            : _itens.Where(i => i.Arquivo.Caminho.Contains(termo, StringComparison.OrdinalIgnoreCase)).ToList();

        Lista.SelectionChanged -= AoSelecionar;
        // Consultas sucessivas podem produzir a mesma lista. Reuse os contêineres e a rolagem.
        if (Lista.ItemsSource is not List<ItemArquivo> anteriores || !anteriores.SequenceEqual(visiveis))
            Lista.ItemsSource = visiveis;
        Lista.SelectedItem = _selecionado;
        Lista.SelectionChanged += AoSelecionar;
        Titulo.Text = Textos.Formatar("DiffTotalArquivos", visiveis.Count);
    }

    ItemArquivo Item(ArquivoAlterado a)
    {
        var cor = a.Tipo switch
        {
            TipoAlteracao.Novo or TipoAlteracao.Adicionado => _cores.Sucesso,
            TipoAlteracao.Excluido => _cores.Perigo,
            TipoAlteracao.Renomeado => _cores.Destaque,
            _ => _cores.Ambar,
        };
        return new(a, _cores.Pincel(cor), _cores.Pincel(Color.FromArgb(0x38, cor.R, cor.G, cor.B)));
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e)
    {
        _selecionado = Lista.SelectedItem as ItemArquivo;
        if (Selecionado is { } a) Escolheu?.Invoke(a);
    }

    internal static System.Windows.Controls.MenuItem CriarAcaoLocal(ItemArquivo item, Action<ArquivoAlterado> executar)
    {
        var acao = new System.Windows.Controls.MenuItem { Header = item.AcaoLocal };
        acao.Click += (_, _) => executar(item.Arquivo);
        return acao;
    }

    void AoAtualizar(object sender, RoutedEventArgs e) => PediuAtualizar?.Invoke();

    void AoMarcar(object sender, RoutedEventArgs e) => MarcacaoMudou?.Invoke();

    void AoRecolher(object sender, RoutedEventArgs e) => PediuRecolher?.Invoke();
}
