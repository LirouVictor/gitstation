using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Conflito;
using GitStation.Core.Diff;

namespace GitStation.App.Modulos.CherryPick;

/// <summary>Fila de cherry-pick. Só liga controles ao ViewModel; as regras moram no Core.</summary>
public partial class JanelaFila : JanelaBase
{
    readonly FilaViewModel _modelo;
    readonly JanelaConflito.Fabrica _conflitos;
    readonly JanelaDiff.Fabrica _diff;

    readonly LeituraDePrevia _leituraDosArquivos = new();
    readonly ServicoDiff _servicoDiff;

    public JanelaFila(ContextoDeJanela contexto, FilaViewModel modelo, JanelaConflito.Fabrica conflitos,
        JanelaDiff.Fabrica diff, ServicoDiff servicoDiff) : base(contexto)
    {
        (_modelo, _conflitos) = (modelo, conflitos);
        (_diff, _servicoDiff) = (diff, servicoDiff);
        DataContext = modelo;
        InitializeComponent();
        _modelo.PediuResolverAqui += AoPedirResolver;
        _modelo.PropertyChanged += AoMudarArquivos;
        Loaded += (_, _) => AtualizarArquivosAsync().SemEsperar();
        Closed += (_, _) =>
        {
            _modelo.PropertyChanged -= AoMudarArquivos;
            _leituraDosArquivos.Cancelar();
            _modelo.Dispose();
        };
    }

    public FilaViewModel Modelo => _modelo;

    void AoMudarArquivos(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilaViewModel.ListaDeArquivos)) AtualizarArquivosAsync().SemEsperar();
    }

    Task AtualizarArquivosAsync() => _leituraDosArquivos.LerAsync(async cancelar =>
    {
        var item = _modelo.PausadoEm?.Item;
        if (item is null || item.Arquivos.Count == 0)
        {
            ArquivosDaPausa.ItemsSource = null;
            return;
        }

        var arquivos = item.Arquivos.Select(a => new ArquivoAlterado(a, TipoAlteracao.EmConflito)).ToList();
        var atualizados = await _servicoDiff.IncluirContagensAsync(item.Caminho, arquivos, EscopoDoDiff.Todas, cancelar);
        if (!cancelar.IsCancellationRequested) ArquivosDaPausa.ItemsSource = atualizados;
    });

    async void AoIniciar(object sender, RoutedEventArgs e) => await _modelo.IniciarAsync();

    void AoParar(object sender, RoutedEventArgs e) => _modelo.PararApos();

    void AoLimpar(object sender, RoutedEventArgs e) => _modelo.Limpar();

    void AoResolverAqui(object sender, RoutedEventArgs e) => _modelo.ResolverAqui();

    async void AoJaResolvi(object sender, RoutedEventArgs e) => await _modelo.JaResolviAsync();

    async void AoPular(object sender, RoutedEventArgs e) => await _modelo.PularAsync();

    async void AoTentarDeNovo(object sender, RoutedEventArgs e) => await _modelo.TentarDeNovoAsync();

    async void AoAbortar(object sender, RoutedEventArgs e) => await _modelo.AbortarAsync();

    void AoSubir(object sender, RoutedEventArgs e) => _modelo.Mover(Passo(sender), -1);

    void AoDescer(object sender, RoutedEventArgs e) => _modelo.Mover(Passo(sender), 1);

    void AoRemover(object sender, RoutedEventArgs e) => _modelo.Remover(Passo(sender));

    void AoVerDiff(object sender, RoutedEventArgs e)
    {
        if (Passo(sender)?.Item is not { } item) return;
        _diff.AbrirAsync(new(item.Caminho, Revisoes: new(item.Hash)), this).SemEsperar();
    }

    void AoTeclaNaLista(object sender, KeyEventArgs e)
    {
        var tecla = e.Key == Key.System ? e.SystemKey : e.Key;
        if (tecla == Key.Delete) _modelo.Remover(_modelo.Selecionado);
        else if (tecla == Key.Up && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) _modelo.Mover(_modelo.Selecionado, -1);
        else if (tecla == Key.Down && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) _modelo.Mover(_modelo.Selecionado, 1);
        else return;
        e.Handled = true;
    }

    // O editor de conflito do módulo Diff já faz o git add de cada arquivo salvo.
    async void AoPedirResolver(string repo) => await _conflitos.AbrirAsync(repo, this);

    static PassoDaFila? Passo(object sender) => (sender as FrameworkElement)?.DataContext as PassoDaFila;
}
