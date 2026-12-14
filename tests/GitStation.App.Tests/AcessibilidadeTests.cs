using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GitStation.App.Animacoes;
using GitStation.App.Controles;
using GitStation.App.Tema;

namespace GitStation.App.Tests;

[Collection("Movimento")]
public sealed class AcessibilidadeTests
{
    [Fact]
    public void Pilula_compacta_tem_nome_para_leitor_de_tela()
    {
        WpfDeTeste.Executar(() =>
        {
            var pilula = new Pilula { Texto = "Fetch", Compacta = true };
            AutomationProperties.GetName(pilula).Should().Be("Fetch");
        });
    }

    [Fact]
    public void Contorno_de_foco_da_pilula_do_segmento_e_do_chip_so_aparece_pelo_teclado()
    {
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var foco = (Style)Application.Current.FindResource("Foco.Pilula");
            // Como FocusVisualStyle, o WPF só desenha o contorno quando o foco chega pelo teclado; um gatilho de IsKeyboardFocused
            // no template acenderia também com o Focus() do código depois de um clique.
            var pilula = (Style)Application.Current.FindResource(typeof(Pilula));
            pilula.Setters.OfType<Setter>().Single(s => s.Property == FrameworkElement.FocusVisualStyleProperty).Value.Should().BeSameAs(foco);
            var template = (ControlTemplate)pilula.Setters.OfType<Setter>().Single(s => s.Property == Control.TemplateProperty).Value;
            template.Triggers.OfType<Trigger>().Should().NotContain(t => t.Property == UIElement.IsKeyboardFocusedProperty);
            var segmento = (Style)Application.Current.FindResource("Segmento");
            segmento.Setters.OfType<Setter>().Single(s => s.Property == FrameworkElement.FocusVisualStyleProperty).Value.Should().BeSameAs(foco);
            var chip = (Style)Application.Current.FindResource(typeof(Chip));
            chip.Setters.OfType<Setter>().Single(s => s.Property == FrameworkElement.FocusVisualStyleProperty).Value
                .Should().BeSameAs(Application.Current.FindResource("Foco.Chip"));
            ((ControlTemplate)chip.Setters.OfType<Setter>().Single(s => s.Property == Control.TemplateProperty).Value).Triggers.OfType<Trigger>()
                .Should().NotContain(t => t.Property == UIElement.IsKeyboardFocusedProperty);
        });
    }

    [Fact]
    public void Campo_de_busca_tem_nome()
    {
        WpfDeTeste.Executar(() => AutomationProperties.GetName(new CampoDeBusca()).Should().Be("Buscar"));
    }

    [Fact]
    public void Enter_e_espaco_repetem_o_clique_do_mouse_e_outras_teclas_nao()
    {
        WpfDeTeste.Executar(() =>
        {
            var cartao = new Border();
            var cliques = 0;
            cartao.MouseLeftButtonUp += (_, _) => cliques++;
            AcessoPorTeclado.SetAtivar(cartao, true);

            cartao.Focusable.Should().BeTrue();
            foreach (var tecla in new[] { Key.Enter, Key.Space, Key.A })
                cartao.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, tecla) { RoutedEvent = Keyboard.KeyDownEvent, Source = cartao });

            cliques.Should().Be(2);
        });
    }

    [Fact]
    public void Reduzir_movimento_zera_a_duracao_das_animacoes_de_deslocamento()
    {
        WpfDeTeste.Executar(() =>
        {
            var servico = new ServicoDeTransicao();
            try
            {
                servico.ReduzirMovimento = true;
                Animacao.Reduzir.Should().BeTrue();
                Animacao.Movimento(Animacao.Media).TimeSpan.Should().Be(TimeSpan.Zero);

                servico.ReduzirMovimento = false;
                if (SystemParameters.ClientAreaAnimation) Animacao.Movimento(Animacao.Media).Should().Be(Animacao.Media);
            }
            finally
            {
                servico.ReduzirMovimento = false;
            }
        });
    }

    sealed class FakeSource : PresentationSource
    {
        protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() => throw new NotSupportedException();

        public override System.Windows.Media.Visual RootVisual { get; set; } = new System.Windows.Media.DrawingVisual();

        public override bool IsDisposed => false;
    }
}
