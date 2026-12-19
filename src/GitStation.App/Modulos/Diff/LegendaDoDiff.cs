using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Localizacao;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Modulos.Diff;

internal static class LegendaDoDiff
{
    internal static StackPanel Montar(bool conflito, string nomeDoTema, PaletaDoEditor paleta)
    {
        var tema = MontadorDoTemaMonaco.Montar(paleta);
        var conteudo = new StackPanel { MinWidth = 300 };
        var editor = Secao(conteudo, Textos.Formatar("DiffLegendaEditor", nomeDoTema));
        if (conflito)
        {
            Adicionar(editor, "DiffLegendaConflito", AmostraDoEditor(tema, tema.Css["--conflito"], 0.27));
            Adicionar(editor, "DiffLegendaAdicao", AmostraDoEditor(tema, tema.Css["--adicao"], 0.25));
            Adicionar(editor, "DiffLegendaRemocao", AmostraDoEditor(tema, tema.Css["--exclusao"], 0.25));
            Adicionar(editor, "DiffLegendaAlteracao", AmostraDoEditor(tema, tema.Css["--alteracao"], 0.20));
            Adicionar(editor, "DiffLegendaEscolha", AmostraDoEditor(tema, tema.Css["--escolhido"]));
        }
        else
        {
            Adicionar(editor, "DiffLegendaAdicao", AmostraDoEditor(tema, tema.Cores["diffEditor.insertedLineBackground"]));
            Adicionar(editor, "DiffLegendaRemocao", AmostraDoEditor(tema, tema.Cores["diffEditor.removedLineBackground"]));
        }

        var arquivos = Secao(conteudo, Textos.Ler("DiffLegendaArquivos"));
        Adicionar(arquivos, "DiffLegendaArquivoNovo", AmostraDoApp("SystemFillColorSuccessBrush"));
        Adicionar(arquivos, "DiffLegendaArquivoExcluido", AmostraDoApp("SystemFillColorCriticalBrush"));
        Adicionar(arquivos, "DiffLegendaArquivoModificado", AmostraDoApp("SystemFillColorCautionBrush"));
        Adicionar(arquivos, "DiffLegendaArquivoConflito", AmostraDoApp("SystemFillColorCautionBrush"));
        Adicionar(arquivos, "DiffLegendaArquivoRenomeado", new Border
        {
            Background = new SolidColorBrush(CoresDiff.Token("SystemAccentColorPrimary", Colors.DodgerBlue)),
        });

        if (conflito)
        {
            var botoes = Secao(conteudo, Textos.Ler("DiffLegendaEscolhas"));
            Adicionar(botoes, "DiffLegendaLadoAtual", AmostraDoApp(TonsDeCor.Chave(TomDeCor.Vermelho)));
            Adicionar(botoes, "DiffLegendaLadoEntrando", AmostraDoApp(TonsDeCor.Chave(TomDeCor.Verde)));
            Adicionar(botoes, "DiffLegendaAmbos", AmostraDoApp(TonsDeCor.Chave(TomDeCor.Roxo)));
        }
        return conteudo;
    }

    static StackPanel Secao(Panel conteudo, string titulo)
    {
        var secao = new StackPanel { Margin = new Thickness(0, conteudo.Children.Count == 0 ? 0 : 12, 0, 0) };
        secao.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        conteudo.Children.Add(secao);
        return secao;
    }

    static void Adicionar(Panel secao, string chave, Border amostra)
    {
        var linha = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        amostra.Width = 24;
        amostra.Height = 16;
        amostra.Margin = new Thickness(0, 0, 8, 0);
        amostra.CornerRadius = new CornerRadius(3);
        amostra.BorderThickness = new Thickness(1);
        amostra.SetResourceReference(Border.BorderBrushProperty, "Tema.Borda");
        linha.Children.Add(amostra);
        linha.Children.Add(new TextBlock { Text = Textos.Ler(chave), VerticalAlignment = VerticalAlignment.Center });
        secao.Children.Add(linha);
    }

    static Border AmostraDoApp(string recurso)
    {
        var amostra = new Border();
        amostra.SetResourceReference(Border.BackgroundProperty, recurso);
        return amostra;
    }

    static Border AmostraDoEditor(TemaMonaco tema, string cor, double opacidade = 1)
    {
        // O Monaco usa #RRGGBBAA e o WPF usa #AARRGGBB.
        var argb = cor.Length == 9 ? $"#{cor[7..]}{cor[1..7]}" : cor;
        return new Border
        {
            Background = Pincel(tema.Fundo),
            Child = new Border { Background = Pincel(argb), Opacity = opacidade, CornerRadius = new CornerRadius(2) },
        };
    }

    static SolidColorBrush Pincel(string cor) => new((Color)ColorConverter.ConvertFromString(cor));
}
