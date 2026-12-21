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
    readonly List<LinhaDeSaida> _mostradas = [];
    DispatcherOperation? _sincronizacao;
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
        Sincronizar();
        linhas.CollectionChanged += AoMudarLinhas;
    }

    internal void Desligar()
    {
        if (_linhas is not null) _linhas.CollectionChanged -= AoMudarLinhas;
        _linhas = null;
        _mostradas.Clear();
        _sincronizacao?.Abort();
        _sincronizacao = null;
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

    // O documento acompanha a coleção uma vez por lote, abaixo da entrada (Background) e num só bloco de mudança. Com 5 mil
    // parágrafos, cada mudança refaz o layout do documento inteiro: aplicar linha a linha, acima da entrada, travava a janela
    // enquanto as linhas chegassem.
    void AoMudarLinhas(object? sender, NotifyCollectionChangedEventArgs e) =>
        _sincronizacao ??= Dispatcher.InvokeAsync(Sincronizar, DispatcherPriority.Background);

    void Sincronizar()
    {
        _sincronizacao = null;
        if (_linhas is not { } linhas) return;
        var saem = LinhasQueSairam(linhas);
        BeginChange();
        try
        {
            if (saem < 0)
            {
                Document.Blocks.Clear();
                _mostradas.Clear();
            }
            for (var i = 0; i < saem; i++) Document.Blocks.Remove(Document.Blocks.FirstBlock);
            _mostradas.RemoveRange(0, Math.Max(saem, 0));
            for (var i = _mostradas.Count; i < linhas.Count; i++)
            {
                Adicionar(linhas[i]);
                _mostradas.Add(linhas[i]);
            }
        }
        finally { EndChange(); }
        RolarAoFim();
    }

    // A Saída só tira linhas do começo e põe no fim. Devolve quantas linhas do começo do documento saíram, ou -1 quando o que
    // sobra no documento não é o começo da coleção (Limpar): aí o documento recomeça.
    int LinhasQueSairam(ObservableCollection<LinhaDeSaida> linhas)
    {
        if (linhas.Count == 0) return -1;
        var saem = _mostradas.FindIndex(l => ReferenceEquals(l, linhas[0]));
        if (saem < 0 || _mostradas.Count - saem > linhas.Count) return -1;
        for (var i = saem; i < _mostradas.Count; i++)
            if (!ReferenceEquals(_mostradas[i], linhas[i - saem])) return -1;
        return saem;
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
