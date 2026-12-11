using System.Windows;
using System.Windows.Controls;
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
    internal event Action<RegistroDeAtividade>? AbrirLog;
    internal event Action? AbrirSaidaAoVivo;
    internal event Action? Recolher;
    internal event Action<IReadOnlyList<string>>? SelecionarParaRetomar;
    internal event Func<string, Task>? ConfigurarRemoto;

    LinhaDeAtividade? LinhaSelecionada => Resultados.SelectedItem as LinhaDeAtividade;

    RegistroDeAtividade? Selecionada => LinhaSelecionada?.Registro;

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

    void AtualizarAcoes()
    {
        Retomar.IsEnabled = CaminhosParaRetomar().Any();
        AbrirLogDoLote.IsEnabled = Selecionada is not null;
    }

    IEnumerable<string> CaminhosParaRetomar()
    {
        var caminhos = Selecionada?.CaminhosParaRetomar ?? [];
        return ProjetoSelecionado is { } caminho ? caminhos.Where(c => StringComparer.OrdinalIgnoreCase.Equals(c, caminho)) : caminhos;
    }

    void AoAbrirLog(object sender, RoutedEventArgs e)
    {
        if (Selecionada is { } registro) AbrirLog?.Invoke(registro);
    }

    void AoAbrirSaidaAoVivo(object sender, RoutedEventArgs e) => AbrirSaidaAoVivo?.Invoke();
    void AoRecolher(object sender, RoutedEventArgs e) => Recolher?.Invoke();

    void AoRetomar(object sender, RoutedEventArgs e)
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
