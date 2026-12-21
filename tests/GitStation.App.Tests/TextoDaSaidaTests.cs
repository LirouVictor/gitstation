using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Documents;
using System.Windows.Threading;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Saida;

namespace GitStation.App.Tests;

public sealed class TextoDaSaidaTests
{
    [Fact]
    public void Seleciona_trechos_de_varias_linhas_e_preserva_a_selecao_ao_receber_texto() => WpfDeTeste.Executar(() =>
    {
        ObservableCollection<LinhaDeSaida> linhas = [Linha("início primeiro"), Linha("segundo fim")];
        var campo = new TextoDaSaida();
        campo.Ligar(linhas);
        try
        {
            campo.IsReadOnly.Should().BeTrue();
            var primeira = ((Paragraph)campo.Document.Blocks.FirstBlock).Inlines.FirstInline;
            var segunda = ((Paragraph)campo.Document.Blocks.LastBlock).Inlines.FirstInline;
            campo.Selection.Select(primeira.ContentStart.GetPositionAtOffset("início ".Length), segunda.ContentStart.GetPositionAtOffset("segundo".Length));
            var trecho = $"primeiro{Environment.NewLine}segundo";
            campo.Selection.Text.Should().Be(trecho);

            linhas.Add(Linha("uma nova linha"));
            DrenarAgora();
            campo.Document.Blocks.Count.Should().Be(3);
            campo.Selection.Text.Should().Be(trecho);
            linhas.RemoveAt(0);
            DrenarAgora();
            campo.Document.Blocks.Count.Should().Be(2);
            linhas.Clear();
            DrenarAgora();
            campo.Selection.IsEmpty.Should().BeTrue();
        }
        finally { campo.Desligar(); }
    });

    [Fact]
    public void Linhas_de_varias_threads_chegam_a_tela_num_lote_na_ordem_e_nada_chega_depois_de_fechar() => WpfDeTeste.ExecutarAsync(async () =>
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-saida-");
        var saida = new SaidaDeOperacoes();
        var tela = new ContextoContador(Dispatcher.CurrentDispatcher);
        var anterior = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(tela);
        var modelo = new SaidaViewModel(saida, new PreferenciasDaJanelaServico(
            new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(pasta.FullName), "janela-principal")));
        SynchronizationContext.SetSynchronizationContext(anterior);
        var campo = new TextoDaSaida();
        campo.Ligar(modelo.Linhas);
        try
        {
            if (!modelo.Recolhida) modelo.Alternar();
            int mudancas = 0, ultimas = 0, desenhos = 0;
            modelo.Linhas.CollectionChanged += (_, _) => mudancas++;
            campo.TextChanged += (_, _) => desenhos++;
            modelo.PropertyChanged += (_, e) => ultimas += e.PropertyName == nameof(SaidaViewModel.UltimaLinha) ? 1 : 0;

            // A tela está ocupada enquanto quatro projetos escrevem 12 mil linhas (lote em paralelo); o erro fica além do limite visual.
            Escrever(saida, 4, 3000, (t, i) => t == 0 && i == 10 ? TipoDeLinha.Erro : TipoDeLinha.Normal);
            await Drenar();

            var esperadas = saida.Linhas.TakeLast(5000).ToList();
            modelo.Linhas.Should().Equal(esperadas, "mesma ordem da Saída, até o limite visual");
            modelo.UltimaLinha.Should().BeSameAs(esperadas[^1]);
            modelo.Recolhida.Should().BeFalse("um erro abre a Saída, mesmo fora do limite visual");
            (tela.Posts, mudancas, ultimas).Should().Be((1, 5000, 1), "um lote: só as linhas que ficam na tela entram, sem aviso por linha");
            campo.Document.Blocks.Count.Should().Be(5000);
            desenhos.Should().Be(1, "o documento muda uma vez por lote");
            TextoDe(campo.Document.Blocks.LastBlock).Should().Be(esperadas[^1].Texto);
            string? copiado = null;
            modelo.Copiar += t => copiado = t;
            modelo.CopiarTudoCommand.Execute(null);
            copiado!.Split(Environment.NewLine).Should().HaveCount(12000, "copiar tudo leva o histórico inteiro");

            Escrever(saida, 1, 2, (_, _) => TipoDeLinha.Normal);
            saida.Limpar();
            saida.Escrever("depois de limpar");
            await Drenar();
            modelo.Linhas.Select(l => l.Texto).Should().Equal("depois de limpar");
            campo.Document.Blocks.Count.Should().Be(1);

            Escrever(saida, 1, 3, (_, _) => TipoDeLinha.Erro);
            modelo.Dispose();
            await Drenar();
            modelo.Linhas.Select(l => l.Texto).Should().Equal(["depois de limpar"], "nada chega à tela depois de fechar");
        }
        finally
        {
            campo.Desligar();
            modelo.Dispose();
            pasta.Delete(true);
        }
    });

    /// <summary>Escreve de outras threads com a tela bloqueada: tudo chega à fila antes de a tela poder aplicar.</summary>
    static void Escrever(SaidaDeOperacoes saida, int threads, int porThread, Func<int, int, TipoDeLinha> tipo) =>
        Task.WaitAll([.. Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < porThread; i++) saida.Escrever($"[p{t}] linha {i}", tipo(t, i));
        }))]);

    static void DrenarAgora() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    static Task Drenar() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    static string TextoDe(Block bloco) => new TextRange(bloco.ContentStart, bloco.ContentEnd).Text;

    static LinhaDeSaida Linha(string texto) => new(DateTime.UnixEpoch, texto, TipoDeLinha.Normal);

    /// <summary>Contexto da tela que conta os Post (cada um vira uma operação no dispatcher).</summary>
    sealed class ContextoContador(Dispatcher tela) : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref Posts);
            tela.BeginInvoke(d, state);
        }

        public override SynchronizationContext CreateCopy() => this;
    }
}
