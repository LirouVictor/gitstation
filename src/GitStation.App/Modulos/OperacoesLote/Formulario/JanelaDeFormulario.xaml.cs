using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.OperacoesLote.Formulario;

/// <summary>
/// Diálogo único das operações em lote: monta os campos do <see cref="PedidoDeFormulario"/> e devolve uma
/// <see cref="RespostaDeFormulario"/> (nula se cancelado). Cada operação só descreve o que precisa perguntar.
/// </summary>
public partial class JanelaDeFormulario : JanelaBase, IJanelaComParametro, IJanelaComResultado
{
    public const string Id = "lote.formulario";

    readonly List<(CampoTexto Campo, TextBox Caixa)> _textos = [];
    readonly List<(CampoEscolha Campo, CampoComSugestoes Combo)> _escolhas = [];
    readonly List<(CampoOpcoes Campo, ComboBox Combo)> _opcoes = [];
    readonly List<(CampoCaixa Campo, CheckBox Caixa)> _caixas = [];
    readonly List<CampoLista> _listas = [];
    readonly List<(CampoVarios Campo, System.Collections.ObjectModel.ObservableCollection<string> Valores, CampoComSugestoes Caixa)> _varios = [];
    bool _executandoAcaoDeArquivo;
    ListBox? _ultimaLista;

    public JanelaDeFormulario(ContextoDeJanela contexto) : base(contexto) => InitializeComponent();

    public object? Resultado { get; private set; }

    public void Receber(object? parametro)
    {
        if (parametro is not PedidoDeFormulario pedido) return;
        (Title, Width, Height, Descricao.Text, Confirmar.Content) = (pedido.Titulo, pedido.Largura, pedido.Altura, pedido.Descricao, pedido.Confirmar);
        foreach (var campo in pedido.Campos) Adicionar(campo);
        foreach (var (campo, caixa) in _caixas)
        {
            if (campo.DependeDe is { } chave)
                VincularCaixa(caixa, _caixas.Single(c => c.Campo.Chave == chave).Caixa);
        }
        VincularAmend();
        AjustarRolagem();
    }

    void Incluir(UIElement elemento)
    {
        Corpo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(elemento, Corpo.RowDefinitions.Count - 1);
        Corpo.Children.Add(elemento);
        if (elemento is ListBox lista) _ultimaLista = lista;
    }

    /// <summary>
    /// Uma rolagem só no diálogo. Com lista, ela ocupa a altura que sobra e rola sozinha, sem a rolagem do formulário
    /// por fora (eram duas barras, uma dentro da outra, e o topo do formulário sumia ao rolar). Sem lista, o formulário rola.
    /// </summary>
    void AjustarRolagem()
    {
        if (_ultimaLista is null) return;
        Corpo.RowDefinitions[Grid.GetRow(_ultimaLista)].Height = new GridLength(1, GridUnitType.Star);
        _ultimaLista.ClearValue(MaxHeightProperty);
        Rolagem.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Corpo.Margin = new Thickness(0);
        // Com a lista ocupando a sobra, a janela pode crescer até quase a altura da tela: mais arquivos à vista.
        MaxHeight = Math.Max(MaxHeight, Math.Min(940, SystemParameters.WorkArea.Height - 40));
    }

    void Adicionar(CampoDeFormulario campo)
    {
        if (campo is not (CampoCaixa or CampoAmend or CampoTexto { AtivarCom: not null })) Incluir(Rotulo(campo.Rotulo));
        switch (campo)
        {
            case CampoTexto texto: AdicionarTexto(texto); break;
            case CampoCaixa caixa: AdicionarCaixa(caixa); break;
            case CampoAmend amend: AdicionarAmend(amend); break;
            case CampoEscolha escolha: AdicionarEscolha(escolha); break;
            case CampoVarios varios: AdicionarVarios(varios); break;
            case CampoOpcoes opcoes: AdicionarOpcoes(opcoes); break;
            case CampoInformacao info: AdicionarInformacao(info); break;
            case CampoPreviaDePush push: AdicionarPreviaDePush(push); break;
            case CampoLista lista: AdicionarLista(lista); break;
            case CampoArquivosLocais arquivos: AdicionarArquivosLocais(arquivos); break;
        }
    }

    protected override bool PodeFechar() => !_executandoAcaoDeArquivo;

    TextBlock Rotulo(string texto) =>
        new() { Text = texto, Style = (Style)FindResource("Texto.Legenda"), Margin = new Thickness(0, 10, 0, 4), TextWrapping = TextWrapping.Wrap };

    void AdicionarTexto(CampoTexto campo)
    {
        var caixa = new TextBox { Text = campo.Valor, ToolTip = campo.Dica.Length > 0 ? campo.Dica : null };
        if (campo.VariasLinhas)
            (caixa.AcceptsReturn, caixa.TextWrapping, caixa.MinHeight, caixa.MaxHeight, caixa.VerticalScrollBarVisibility) = (true, TextWrapping.Wrap, 90, 180, ScrollBarVisibility.Auto);
        _textos.Add((campo, caixa));
        if (campo.AtivarCom is { } opcao) AdicionarTextoOpcional(campo, caixa, opcao);
        else Incluir(caixa);
        if (campo.Aviso.Length == 0) return;
        AutomationProperties.SetHelpText(caixa, campo.Aviso);
        var aviso = Rotulo(campo.Aviso);
        aviso.Margin = new Thickness(0, 4, 0, 0);
        aviso.SetResourceReference(TextBlock.ForegroundProperty, "Tema.Laranja");
        Incluir(aviso);
    }

    void AdicionarTextoOpcional(CampoTexto campo, TextBox caixa, string opcao)
    {
        var linha = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var ativar = new CheckBox { Content = opcao, ToolTip = campo.Dica, Margin = new Thickness(0, 0, 12, 0) };
        AutomationProperties.SetName(caixa, campo.Rotulo);
        caixa.IsEnabled = false;
        ativar.Checked += (_, _) =>
        {
            caixa.IsEnabled = true;
            caixa.Focus();
        };
        ativar.Unchecked += (_, _) =>
        {
            caixa.IsEnabled = false;
            caixa.Clear();
        };
        AmendAlterado += () =>
        {
            if (AmendMarcado) ativar.IsChecked = false;
            ativar.IsEnabled = !AmendMarcado;
        };
        linha.Children.Add(ativar);
        linha.Children.Add(caixa);
        Incluir(linha);
    }

    void AdicionarCaixa(CampoCaixa campo)
    {
        var caixa = new CheckBox { Content = campo.Rotulo, IsChecked = campo.Valor, Margin = new Thickness(0, 8, 0, 0) };
        _caixas.Add((campo, caixa));
        Incluir(caixa);
        if (campo.Ajuda.Length == 0) return;
        AutomationProperties.SetHelpText(caixa, campo.Ajuda);
        var ajuda = Rotulo(campo.Ajuda);
        ajuda.Margin = new Thickness(28, 0, 0, 0);
        Incluir(ajuda);
    }

    static void VincularCaixa(CheckBox caixa, CheckBox requisito)
    {
        void Atualizar()
        {
            caixa.IsEnabled = requisito.IsChecked == true;
            if (!caixa.IsEnabled) caixa.IsChecked = false;
        }

        requisito.Checked += (_, _) => Atualizar();
        requisito.Unchecked += (_, _) => Atualizar();
        Atualizar();
    }

    void AdicionarEscolha(CampoEscolha campo)
    {
        var combo = new CampoComSugestoes { ItemsSource = campo.Opcoes, Text = campo.Valor };
        AutomationProperties.SetName(combo, campo.Rotulo);
        _escolhas.Add((campo, combo));
        Incluir(combo);
    }

    void AdicionarVarios(CampoVarios campo)
    {
        var valores = new System.Collections.ObjectModel.ObservableCollection<string>(campo.Valores);
        var caixa = new CampoComSugestoes { ItemsSource = campo.Opcoes, Placeholder = campo.Dica, ToolTip = Textos.Ler("FormVariosDica") };
        var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void Desenhar()
        {
            chips.Children.Clear();
            foreach (var valor in valores)
            {
                var chip = new Chip { Texto = valor, Removivel = true, IsChecked = true, Margin = new Thickness(0, 0, 6, 4), Focusable = false };
                chip.Removido += (_, _) => valores.Remove(valor);
                chips.Children.Add(chip);
            }
        }

        caixa.Confirmou += texto =>
        {
            if (!valores.Contains(texto, StringComparer.OrdinalIgnoreCase)) valores.Add(texto);
            Dispatcher.BeginInvoke(caixa.Limpar);
        };
        valores.CollectionChanged += (_, _) => Desenhar();
        Desenhar();
        _varios.Add((campo, valores, caixa));
        Incluir(caixa);
        Incluir(chips);
    }

    void AdicionarOpcoes(CampoOpcoes campo)
    {
        var combo = new ComboBox { ItemsSource = campo.Opcoes, SelectedItem = campo.Opcoes.Contains(campo.Valor) ? campo.Valor : (campo.Opcoes.Count > 0 ? campo.Opcoes[0] : null) };
        _opcoes.Add((campo, combo));
        Incluir(combo);
    }

    void AdicionarInformacao(CampoInformacao campo)
    {
        var lista = new ListBox
        {
            ItemsSource = campo.Linhas,
            MaxHeight = 200,
            Style = (Style)FindResource("Lista.Virtualizada"),
            ItemTemplate = Modelo("<TextBlock xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Text='{Binding}' TextWrapping='Wrap' Margin='2'/>"),
        };
        Incluir(lista);
        if (campo.AbrirLinha is not { } abrir) return;
        var botao = new Button { Content = Textos.Ler("InterfaceVerDiff"), IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        lista.SelectionChanged += (_, _) => botao.IsEnabled = lista.SelectedIndex >= 0;
        botao.Click += (_, _) => abrir(this, lista.SelectedIndex);
        lista.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(lista, origem) is ListBoxItem)
                abrir(this, lista.SelectedIndex);
        };
        Incluir(botao);
    }

    void AdicionarLista(CampoLista campo)
    {
        _listas.Add(campo);
        Incluir(new ListBox
        {
            ItemsSource = campo.Itens,
            MaxHeight = 240,
            Style = (Style)FindResource("Lista.Virtualizada"),
            ItemTemplate = Modelo("<CheckBox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' IsChecked='{Binding Marcado, Mode=TwoWay}' Content='{Binding Texto}' Margin='2'/>"),
        });
    }

    void AdicionarPreviaDePush(CampoPreviaDePush campo)
    {
        var lista = new ListBox
        {
            ItemsSource = campo.Projetos,
            MaxHeight = 280,
            Style = (Style)FindResource("Lista.Virtualizada"),
            ItemTemplate = (DataTemplate)FindResource("ProjetoDaPreviaDePush"),
        };
        AutomationProperties.SetName(lista, Textos.Ler("FormProjetosNoPush"));
        ScrollViewer.SetHorizontalScrollBarVisibility(lista, ScrollBarVisibility.Disabled);
        Incluir(lista);
    }

    static DataTemplate Modelo(string conteudo) =>
        (DataTemplate)System.Windows.Markup.XamlReader.Parse(
            "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" + conteudo + "</DataTemplate>");

    void AoConfirmar(object sender, RoutedEventArgs e)
    {
        if (_textos.Find(t => t.Campo.Obrigatorio && t.Caixa.IsEnabled && t.Caixa.Text.Trim().Length == 0) is { Caixa: { } vazia })
        {
            vazia.Focus();
            return;
        }

        var resposta = new RespostaDeFormulario();
        foreach (var (campo, caixa) in _textos) resposta.Textos[campo.Chave] = caixa.Text;
        foreach (var (campo, combo) in _escolhas) resposta.Textos[campo.Chave] = combo.Text;
        foreach (var (campo, combo) in _opcoes) resposta.Textos[campo.Chave] = combo.SelectedItem as string ?? "";
        foreach (var (campo, caixa) in _caixas) resposta.Caixas[campo.Chave] = caixa.IsChecked == true;
        if (_amend is { } amend) resposta.Caixas[amend.Campo.Chave] = AmendMarcado;
        foreach (var lista in _listas) resposta.Marcados[lista.Chave] = [.. lista.Itens.Where(i => i.Marcado).Select(i => i.Id)];
        // O que ficou digitado sem Enter também conta: confirmar o diálogo não pode perder o último nome.
        foreach (var (campo, valores, caixa) in _varios)
            resposta.Marcados[campo.Chave] = [.. valores.Concat(caixa.Text.Trim() is { Length: > 0 } t ? [t] : []).Distinct(StringComparer.OrdinalIgnoreCase)];
        Resultado = resposta;
        Close();
    }
}
