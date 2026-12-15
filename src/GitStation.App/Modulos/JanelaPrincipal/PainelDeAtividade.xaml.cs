using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class PainelDeAtividade : UserControl
{
    sealed record OpcaoDeProjeto(string? Chave, string Nome);

    sealed record LinhaDeAtividade(RegistroDeAtividade Registro, LinhaDoResumo Linha, bool NaoExecutada)
    {
        public string Projeto => Linha.Projeto.Length > 0 ? Linha.Projeto : "—";
        public string ChaveDoProjeto => Linha.Caminho ?? Linha.Projeto;
        public string Operacao => $"{Registro.Operacao} · {Registro.Quando.ToLocalTime():g}";
        public Wpf.Ui.Controls.SymbolRegular IconeDaOperacao => ApresentacaoDaAtividade.Aparencia(Registro.Operacao).Icone;
        public TomDeCor TomDaOperacao => ApresentacaoDaAtividade.Aparencia(Registro.Operacao).Tom;
        /// <summary>"Concluído", "Aviso", "Falha" ou "Não executado": a etiqueta colorida; o resto do resultado vai neutro ao lado.</summary>
        public string Estado => NaoExecutada ? Textos.Ler("AtividadeNaoExecutado") : Textos.Ler($"AtividadeResultado{Situacao}");
        public TomDeCor TomDoEstado => NaoExecutada ? TomDeCor.Neutro : Situacao switch
        {
            Situacao.Erro => TomDeCor.Vermelho,
            Situacao.Aviso => TomDeCor.Amarelo,
            _ => TomDeCor.Verde,
        };
        public string Mensagem => NaoExecutada ? "" : Linha.Mensagem.Trim();
        public Situacao Situacao => Linha.Situacao;
        public bool ConfiguraRemoto => Linha.Acao == AcaoDoResultado.ConfigurarRemoto && Linha.Caminho is not null;
        public string Resultado => NaoExecutada ? Textos.Ler("AtividadeNaoExecutado")
            : string.IsNullOrWhiteSpace(Linha.Mensagem) ? Textos.Ler($"AtividadeResultado{Situacao}")
            : $"{Textos.Ler($"AtividadeResultado{Situacao}")} · {Linha.Mensagem}";
    }

    LinhaDeAtividade[] _historico = [];
    bool _atualizandoProjetos;

    public PainelDeAtividade() => InitializeComponent();

    internal event Action<RegistroDeAtividade?>? Carregar;
    /// <summary>A seleção ou os filtros mudaram: o cabeçalho do painel reavalia "Marcar para retomar" e o segmento Log.</summary>
    internal event Action? SelecaoMudou;
    internal event Action<IReadOnlyList<string>>? SelecionarParaRetomar;
    internal event Func<string, Task>? ConfigurarRemoto;
    /// <summary>Duplo clique ou Enter numa linha: o Log daquela operação.</summary>
    internal event Action<RegistroDeAtividade>? AbrirLog;

    LinhaDeAtividade? LinhaSelecionada => Resultados.SelectedItem as LinhaDeAtividade;

    internal RegistroDeAtividade? Selecionada => LinhaSelecionada?.Registro;

    internal bool PodeRetomar => CaminhosParaRetomar().Any();

    string? ProjetoSelecionado => (Projetos.SelectedItem as OpcaoDeProjeto)?.Chave;

    internal void Recarregar(RegistroDeAtividade? preferida = null) => Carregar?.Invoke(preferida ?? Selecionada);

    internal void Focar() => Projetos.Focus();

    internal void LimparFiltros()
    {
        Projetos.SelectedIndex = 0;
        Filtro.SelectedIndex = 0;
    }

    internal void Exibir(IReadOnlyList<RegistroDeAtividade> historico, RegistroDeAtividade? preferida)
    {
        _historico = [.. historico.SelectMany(LinhasDoLote)];
        var projetoAnterior = ProjetoSelecionado;
        var opcoes = _historico.Where(l => l.ChaveDoProjeto.Length > 0).DistinctBy(l => l.ChaveDoProjeto, StringComparer.OrdinalIgnoreCase)
            .OrderBy(l => l.Projeto, StringComparer.CurrentCultureIgnoreCase).Select(l => new OpcaoDeProjeto(l.ChaveDoProjeto, l.Projeto));
        OpcaoDeProjeto[] projetos = [new(null, Textos.Ler("AtividadeTodosProjetos")), .. opcoes];
        _atualizandoProjetos = true;
        Projetos.ItemsSource = projetos;
        Projetos.SelectedItem = projetos.FirstOrDefault(p => StringComparer.OrdinalIgnoreCase.Equals(p.Chave, projetoAnterior)) ?? projetos[0];
        _atualizandoProjetos = false;
        AtualizarResultados(preferida);
    }

    static IEnumerable<LinhaDeAtividade> LinhasDoLote(RegistroDeAtividade registro)
    {
        if (registro.Linhas.Count == 0 && registro.NaoExecutadas.Count == 0)
        {
            var situacao = registro.Situacao switch { SituacaoDaAtividade.Erro => Situacao.Erro, SituacaoDaAtividade.Aviso => Situacao.Aviso, _ => Situacao.Ok };
            return [new(registro, new("", situacao, ""), false)];
        }
        return registro.Linhas.Select(l => new LinhaDeAtividade(registro, l, false))
            .Concat(registro.NaoExecutadas.Select(l => new LinhaDeAtividade(registro, l, true)));
    }

    void AoFiltrar(object sender, SelectionChangedEventArgs e)
    {
        if (Resultados is not null && !_atualizandoProjetos) AtualizarResultados();
    }

    void AtualizarResultados(RegistroDeAtividade? preferida = null)
    {
        var anterior = LinhaSelecionada;
        var projeto = ProjetoSelecionado;
        var filtradas = _historico.Where(l =>
            (projeto is null || StringComparer.OrdinalIgnoreCase.Equals(projeto, l.ChaveDoProjeto)) && (Filtro.SelectedIndex switch
        {
            1 => !l.NaoExecutada && l.Situacao == Situacao.Ok,
            2 => !l.NaoExecutada && l.Situacao == Situacao.Aviso,
            3 => !l.NaoExecutada && l.Situacao == Situacao.Erro,
            4 => l.NaoExecutada,
            _ => true,
        })).ToArray();
        Resultados.ItemsSource = filtradas;
        var lote = preferida ?? anterior?.Registro;
        Resultados.SelectedItem = filtradas.FirstOrDefault(l => l == anterior && l.Registro == lote)
            ?? filtradas.FirstOrDefault(l => l.Registro == lote) ?? filtradas.FirstOrDefault();
        Resultados.Visibility = filtradas.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CabecalhoDosResultados.Visibility = Resultados.Visibility;
        Vazio.Text = Textos.Ler(_historico.Length == 0 ? "AtividadeSemOperacoes" : "AtividadeSemResultados");
        Vazio.Visibility = filtradas.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        AtualizarAcoes();
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e) => AtualizarAcoes();

    void AoClicarDuasVezes(object sender, MouseButtonEventArgs e)
    {
        // Só na linha: o duplo clique na barra de rolagem não abre nada.
        if (e.OriginalSource is not DependencyObject origem || ItemsControl.ContainerFromElement(Resultados, origem) is not ListBoxItem) return;
        AbrirLogDaSelecionada();
        e.Handled = true;
    }

    void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        AbrirLogDaSelecionada();
        e.Handled = true;
    }

    internal void AbrirLogDaSelecionada()
    {
        if (Selecionada is { } registro) AbrirLog?.Invoke(registro);
    }

    void AtualizarAcoes() => SelecaoMudou?.Invoke();

    IEnumerable<string> CaminhosParaRetomar()
    {
        var caminhos = Selecionada?.CaminhosParaRetomar ?? [];
        return ProjetoSelecionado is { } caminho ? caminhos.Where(c => StringComparer.OrdinalIgnoreCase.Equals(c, caminho)) : caminhos;
    }

    internal void Retomar()
    {
        var caminhos = CaminhosParaRetomar().ToArray();
        if (caminhos.Length > 0) SelecionarParaRetomar?.Invoke(caminhos);
    }

    async void AoConfigurarRemoto(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LinhaDeAtividade { Linha.Caminho: { } caminho } }
            && ConfigurarRemoto is { } configurar) await configurar(caminho);
    }
}
