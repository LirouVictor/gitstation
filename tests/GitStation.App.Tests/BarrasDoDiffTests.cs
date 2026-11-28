using System.Windows;
using System.Windows.Media;
using GitStation.App.Controles;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Tests;

/// <summary>A barra do conflito e a do diff quebram linha quando falta largura: nenhum botão fica por baixo de "Exibir".</summary>
public sealed class BarrasDoDiffTests
{
    [Theory]
    [InlineData(1300)]
    [InlineData(1000)]
    [InlineData(700)]
    public void Barra_do_conflito_nao_sobrepoe_botoes(double largura)
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new PainelConflitoMonaco();
            painel.BotaoAtual.Texto = "Manter a develop";
            painel.BotaoEntrando.Texto = "Usar da feature/desconto-progressivo";
            Medir(painel, largura);

            var direita = Retangulo(painel.BotaoExibir, painel);
            foreach (var botao in new[] { painel.BotaoAtual, painel.BotaoEntrando, painel.BotaoDois, painel.BotaoDesfazer, painel.BotaoRefazer })
            {
                var r = Retangulo(botao, painel);
                r.IntersectsWith(direita).Should().BeFalse($"{botao.Texto} em {r} cruza Exibir em {direita} com {largura} px");
                r.Right.Should().BeLessThanOrEqualTo(direita.Left + 0.5, $"{botao.Texto} fica à esquerda de Exibir");
            }
        });
    }

    [Fact]
    public void Barra_do_diff_tem_pilulas_coloridas_e_nao_sobrepoe_botoes()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var painel = new PainelMonaco();
            painel.AcoesTrecho.Visibility = Visibility.Visible;
            painel.AcaoIndice.Texto = "Adicionar à staging";
            Medir(painel, 600);

            var direita = Retangulo(painel.BotaoExibir, painel);
            foreach (var botao in new[] { painel.AcaoIndice, painel.DescartarTrecho })
                Retangulo(botao, painel).IntersectsWith(direita).Should().BeFalse(botao.Texto);
            painel.DescartarTrecho.Cor.Should().Be(Application.Current.Resources["Tema.Vermelho"], "descartar na cor de perigo do tema");
        });
    }

    static void Medir(FrameworkElement painel, double largura)
    {
        painel.Measure(new Size(largura, 600));
        painel.Arrange(new Rect(0, 0, largura, 600));
        painel.UpdateLayout();
    }

    static Rect Retangulo(Pilula botao, Visual raiz) =>
        botao.TransformToAncestor(raiz).TransformBounds(new Rect(0, 0, botao.ActualWidth, botao.ActualHeight));
}
