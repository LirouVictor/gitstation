using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff;
using GitStation.Core;
using GitStation.Core.Historico;
using GitStation.Core.Projetos;
using GitStation.App.Localizacao;

namespace GitStation.App.Modulos.CherryPick;

public sealed record LinhaDeBuscaDeAlteracoes(Projeto Projeto, AlteracaoEncontrada? Alteracao, string? Erro = null)
{
    public string Titulo => Alteracao is { } a ? a.Assunto : Textos.Formatar("BuscaFalhaEm", Projeto.Nome);
    public string Detalhe => Alteracao is { } a ? $"{Projeto.Nome} · {a.Caminho} · {a.HashCurto} · {a.Data.ToLocalTime():d}" : Erro ?? "";
}

public partial class JanelaBuscaDeAlteracoes : JanelaBase, IJanelaComParametro
{
    public const string Id = "git.buscar-alteracoes";
    readonly BuscaDeAlteracoes _busca;
    readonly JanelaDiff.Fabrica _diff;
    readonly TimeProvider _relogio;
    readonly ObservableCollection<LinhaDeBuscaDeAlteracoes> _resultados = [];
    Projeto[] _projetos = [];
    CancellationTokenSource? _emCurso;
    int _consultados;
    int _achados;
    int _truncados;
    int _falhas;
    string _textoBuscado = "";

    public JanelaBuscaDeAlteracoes(ContextoDeJanela contexto, BuscaDeAlteracoes busca, JanelaDiff.Fabrica diff,
        ExploradorGit explorador, TimeProvider? relogio = null) : base(contexto)
    {
        (_busca, _diff, _relogio) = (busca, diff, relogio ?? TimeProvider.System);
        _explorador = explorador;
        InitializeComponent();
        Resultados.ItemsSource = _resultados;
        Loaded += (_, _) => Arquivo.Focus();
        Closed += (_, _) => { CancelarBusca(); CancelarSugestoes(); };
        AtualizarBotoes();
    }

    public void Receber(object? parametro)
    {
        if (parametro is not IReadOnlyList<Projeto> projetos) return;
        var distintos = projetos.DistinctBy(p => p.Caminho, StringComparer.OrdinalIgnoreCase).ToArray();
        if (_projetos.SequenceEqual(distintos)) return;
        CancelarBusca();
        CancelarSugestoes();
        Arquivo.ItemsSource = null;
        _projetos = distintos;
        _resultados.Clear();
        Projetos.Text = distintos.Length == 1 ? distintos[0].Nome : Textos.Formatar("BuscaProjetos", distintos.Length);
        Projetos.ToolTip = string.Join(", ", distintos.Select(p => p.Nome));
        Estado.Text = "";
        AtualizarBotoes();
    }

    void AoEditar(object sender, TextChangedEventArgs e) => AtualizarBotoes();

    void AtualizarBotoes()
    {
        if (Buscar is null) return;
        var livre = _emCurso is null;
        Arquivo.IsEnabled = Texto.IsEnabled = Escopo.IsEnabled = Periodo.IsEnabled = livre;
        if (FiltroDeBranch is not null) FiltroDeBranch.IsEnabled = livre;
        if (FiltroDeDatas is not null) FiltroDeDatas.IsEnabled = livre;
        Buscar.IsEnabled = livre && _projetos.Length > 0
            && (!string.IsNullOrWhiteSpace(Arquivo.Text) || !string.IsNullOrWhiteSpace(Texto.Text));
        Cancelar.IsEnabled = _emCurso is { IsCancellationRequested: false };
    }

    async void AoBuscar(object sender, RoutedEventArgs e) => await BuscarAsync();

    internal async Task BuscarAsync()
    {
        if (!Buscar.IsEnabled) return;
        var filtro = ObterFiltro();
        if (!filtro.EhOk)
        {
            Estado.Text = filtro.Erro.Causa;
            return;
        }
        CancelarSugestoes();
        using var execucao = new CancellationTokenSource();
        _emCurso = execucao;
        _resultados.Clear();
        (_consultados, _achados, _truncados, _falhas) = (0, 0, 0, 0);
        _textoBuscado = filtro.Valor.Texto;
        Estado.Text = Textos.Formatar("BuscaConsultando", _projetos.Length);
        AtualizarBotoes();
        try
        {
            await _busca.BuscarProjetosAsync(_projetos, filtro.Valor, (projeto, resultado) => Dispatcher.InvokeAsync(() =>
            {
                if (_emCurso == execucao && !execucao.IsCancellationRequested) ExibirProjeto(projeto, resultado);
            }).Task, execucao.Token);
            if (_emCurso == execucao && _achados > 0) Estado.Text = Resumo();
            else if (_emCurso == execucao && _falhas == 0) Estado.Text = Textos.Ler("BuscaNenhuma");
        }
        catch (OperationCanceledException) when (execucao.IsCancellationRequested)
        {
            if (_emCurso == execucao) Estado.Text = Textos.Formatar("BuscaCancelada", Resumo());
        }
        catch (Exception ex)
        {
            if (_emCurso == execucao) Estado.Text = Textos.Formatar("BuscaInterrompida", ex.Message);
        }
        finally
        {
            if (_emCurso == execucao)
            {
                _emCurso = null;
                AtualizarBotoes();
            }
        }
    }

    void ExibirProjeto(Projeto projeto, Resultado<AlteracoesEncontradas> resultado)
    {
        _consultados++;
        if (resultado.EhOk)
        {
            _achados += resultado.Valor.Itens.Count;
            if (resultado.Valor.Truncada) _truncados++;
            foreach (var alteracao in resultado.Valor.Itens) _resultados.Add(new(projeto, alteracao));
        }
        else
        {
            _falhas++;
            _resultados.Add(new(projeto, null, resultado.Erro.ToString()));
        }
        Estado.Text = Resumo();
    }

    string Resumo()
    {
        var limite = _truncados == 0 ? "" : Textos.Formatar("BuscaLimite", _truncados);
        var falhas = _falhas == 0 ? "" : Textos.Formatar("BuscaComFalha", _falhas);
        return Textos.Formatar("BuscaResumo", _consultados, _projetos.Length, Plural.De(_achados, "Resultados")) + falhas + limite;
    }

    void AoCancelar(object sender, RoutedEventArgs e)
    {
        _emCurso?.Cancel();
        AtualizarBotoes();
    }

    void CancelarBusca()
    {
        var anterior = _emCurso;
        _emCurso = null;
        anterior?.Cancel();
    }

    void AoSelecionar(object sender, SelectionChangedEventArgs e) =>
        VerDiff.IsEnabled = Resultados.SelectedItem is LinhaDeBuscaDeAlteracoes { Alteracao: not null };

    async void AoVerDiff(object sender, RoutedEventArgs e) => await AbrirResultadoAsync();

    async void AoDuploClique(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(Resultados, origem) is ListBoxItem)
            await AbrirResultadoAsync();
    }

    async void AoTeclaNaLista(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await AbrirResultadoAsync();
    }

    async Task AbrirResultadoAsync()
    {
        if (Resultados.SelectedItem is not LinhaDeBuscaDeAlteracoes { Alteracao: { } alteracao } linha) return;
        await _diff.AbrirAsync(new(linha.Projeto.Caminho, alteracao.Caminho, new(alteracao.Hash)), this,
            textoParaRealcar: _textoBuscado);
    }
}
