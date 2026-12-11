using System.Windows;
using System.Windows.Controls;
using GitStation.App.Localizacao;
using GitStation.Core.Operacoes;

namespace GitStation.App.Modulos.JanelaPrincipal;

public partial class PainelDeAtividade : UserControl
{
    sealed record OpcaoDeAtividade(RegistroDeAtividade Registro, string Titulo);

    sealed record LinhaDeAtividade(LinhaDoResumo Linha, bool NaoExecutada)
    {
        public string Projeto => Linha.Projeto;
        public Situacao Situacao => Linha.Situacao;
        public bool ConfiguraRemoto => Linha.Acao == AcaoDoResultado.ConfigurarRemoto && Linha.Caminho is not null;
        public string Resultado => NaoExecutada ? Textos.Ler("AtividadeNaoExecutado")
            : string.IsNullOrWhiteSpace(Linha.Mensagem) ? Textos.Ler($"AtividadeResultado{Situacao}")
            : $"{Textos.Ler($"AtividadeResultado{Situacao}")} · {Linha.Mensagem}";
    }

    public PainelDeAtividade() => InitializeComponent();

    internal event Action<RegistroDeAtividade?>? Carregar;
    internal event Action<RegistroDeAtividade>? AbrirLog;
    internal event Action? AbrirSaidaAoVivo;
    internal event Action? Recolher;
    internal event Action<IReadOnlyList<string>>? SelecionarParaRetomar;
    internal event Func<string, Task>? ConfigurarRemoto;

    RegistroDeAtividade? Selecionada => (Operacoes.SelectedItem as OpcaoDeAtividade)?.Registro;

    internal void Recarregar(RegistroDeAtividade? preferida = null) => Carregar?.Invoke(preferida ?? Selecionada);

    internal void Focar() => Operacoes.Focus();

    internal void Exibir(IReadOnlyList<RegistroDeAtividade> historico, RegistroDeAtividade? preferida)
    {
        var opcoes = historico.Select(r => new OpcaoDeAtividade(r,
            $"{ApresentacaoDaAtividade.Titulo(r)} · {r.Quando.ToLocalTime():g}")).ToArray();
        Operacoes.ItemsSource = opcoes;
        Operacoes.SelectedItem = opcoes.FirstOrDefault(o => o.Registro == preferida) ?? opcoes.FirstOrDefault();
        AtualizarResultados();
    }

    void AoFiltrar(object sender, SelectionChangedEventArgs e)
    {
        if (Resultados is not null) AtualizarResultados();
    }

    void AtualizarResultados()
    {
        var registro = Selecionada;
        IEnumerable<LinhaDeAtividade> linhas = registro is null ? [] :
            registro.Linhas.Select(l => new LinhaDeAtividade(l, false))
                .Concat(registro.NaoExecutadas.Select(l => new LinhaDeAtividade(l, true)));
        var filtradas = linhas.Where(l => Filtro.SelectedIndex switch
        {
            1 => !l.NaoExecutada && l.Situacao == Situacao.Ok,
            2 => !l.NaoExecutada && l.Situacao == Situacao.Aviso,
            3 => !l.NaoExecutada && l.Situacao == Situacao.Erro,
            4 => l.NaoExecutada,
            _ => true,
        }).ToArray();
        Resultados.ItemsSource = filtradas;
        Resultados.Visibility = filtradas.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CabecalhoDosResultados.Visibility = Resultados.Visibility;
        Vazio.Text = Textos.Ler(Operacoes.Items.Count == 0 ? "AtividadeSemOperacoes" : "AtividadeSemResultados");
        Vazio.Visibility = filtradas.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Retomar.IsEnabled = registro?.CaminhosParaRetomar.Count > 0;
        AbrirLogDoLote.IsEnabled = registro is not null;
    }

    void AoAbrirLog(object sender, RoutedEventArgs e)
    {
        if (Selecionada is { } registro) AbrirLog?.Invoke(registro);
    }

    void AoAbrirSaidaAoVivo(object sender, RoutedEventArgs e) => AbrirSaidaAoVivo?.Invoke();
    void AoRecolher(object sender, RoutedEventArgs e) => Recolher?.Invoke();

    void AoRetomar(object sender, RoutedEventArgs e)
    {
        if (Selecionada is { CaminhosParaRetomar.Count: > 0 } registro)
            SelecionarParaRetomar?.Invoke(registro.CaminhosParaRetomar);
    }

    async void AoConfigurarRemoto(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LinhaDeAtividade { Linha.Caminho: { } caminho } }
            && ConfigurarRemoto is { } configurar) await configurar(caminho);
    }
}
