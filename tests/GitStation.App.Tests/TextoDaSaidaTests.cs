using System.Collections.ObjectModel;
using System.Windows.Documents;
using GitStation.App.Modulos.JanelaPrincipal;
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
            campo.Selection.Text.Should().Be(trecho);
            linhas.RemoveAt(0);
            campo.Document.Blocks.Count.Should().Be(2);
            linhas.Clear();
            campo.Selection.IsEmpty.Should().BeTrue();
        }
        finally { campo.Desligar(); }
    });

    static LinhaDeSaida Linha(string texto) => new(DateTime.UnixEpoch, texto, TipoDeLinha.Normal);
}
