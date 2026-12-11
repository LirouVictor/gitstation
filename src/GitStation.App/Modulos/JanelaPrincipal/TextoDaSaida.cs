using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using GitStation.Core.Saida;

namespace GitStation.App.Modulos.JanelaPrincipal;

/// <summary>Exibe o log com seleção de texto contínua, inclusive entre linhas.</summary>
public sealed class TextoDaSaida : RichTextBox
{
    ObservableCollection<LinhaDeSaida>? _linhas;
    DispatcherOperation? _rolagem;

    public TextoDaSaida()
    {
        IsReadOnly = true;
        IsUndoEnabled = false;
        Document = new FlowDocument { PagePadding = new Thickness(0) };
    }

    internal void Ligar(ObservableCollection<LinhaDeSaida> linhas)
    {
        Desligar();
        _linhas = linhas;
        Document.Blocks.Clear();
        foreach (var linha in linhas) Adicionar(linha);
        linhas.CollectionChanged += AoMudarLinhas;
        RolarAoFim();
    }

    internal void Desligar()
    {
        if (_linhas is not null) _linhas.CollectionChanged -= AoMudarLinhas;
        _linhas = null;
        _rolagem?.Abort();
        _rolagem = null;
    }

    internal void ExibirHistorico(IReadOnlyList<LinhaDeSaida> linhas)
    {
        Desligar();
        Document.Blocks.Clear();
        foreach (var linha in linhas) Adicionar(linha);
        CaretPosition = Document.ContentStart;
        ScrollToHome();
    }

    void AoMudarLinhas(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset) Document.Blocks.Clear();
        if (e.Action == NotifyCollectionChangedAction.Remove && Document.Blocks.FirstBlock is { } primeira)
            Document.Blocks.Remove(primeira);
        if (e.NewItems is null) return;
        foreach (LinhaDeSaida linha in e.NewItems) Adicionar(linha);
        RolarAoFim();
    }

    /// <summary>Rola até a última linha com este texto (o título do resumo de uma operação). Falso se ela já saiu da Saída.</summary>
    internal bool RolarAte(string texto)
    {
        for (var bloco = Document.Blocks.LastBlock; bloco is not null; bloco = bloco.PreviousBlock)
        {
            if (bloco is not Paragraph { Inlines.FirstInline: Run run } || run.Text != texto) continue;
            _rolagem?.Abort();
            _rolagem = null;
            var topo = bloco.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
            ScrollToVerticalOffset(Math.Max(0, VerticalOffset + topo - 4));
            return true;
        }

        return false;
    }

    void RolarAoFim()
    {
        if (_rolagem is not null) return;
        _rolagem = Dispatcher.InvokeAsync(() =>
        {
            _rolagem = null;
            if (Selection.IsEmpty && !IsMouseCaptureWithin) ScrollToEnd();
        }, DispatcherPriority.Background);
    }

    void Adicionar(LinhaDeSaida linha)
    {
        var paragrafo = new Paragraph(new Run(linha.Texto)) { Margin = new Thickness(0) };
        paragrafo.SetResourceReference(ForegroundProperty, linha.Tipo switch
        {
            TipoDeLinha.Titulo => "Tema.ConsoleTitulo",
            TipoDeLinha.Ok => "Tema.ConsoleOk",
            TipoDeLinha.Aviso => "Tema.ConsoleAviso",
            TipoDeLinha.Erro => "Tema.ConsoleErro",
            TipoDeLinha.Comando => "Tema.ConsoleComando",
            TipoDeLinha.Fraco => "Tema.ConsoleTextoFraco",
            _ => "Tema.ConsoleTexto",
        });
        if (linha.Tipo == TipoDeLinha.Comando) paragrafo.FontWeight = FontWeights.SemiBold;
        if (linha.Tipo == TipoDeLinha.Titulo) paragrafo.FontWeight = FontWeights.Bold;
        Document.Blocks.Add(paragrafo);
    }
}
