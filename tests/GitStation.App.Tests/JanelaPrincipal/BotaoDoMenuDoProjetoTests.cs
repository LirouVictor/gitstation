using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>
/// Botão de ações do projeto, na segunda coluna da grade: aparece só com o mouse sobre a linha (antes ficava visível depois do clique,
/// porque o foco continuava na linha) e usa ícone, não o glifo "⋯", que ficava baixo na caixa.
/// </summary>
public sealed class BotaoDoMenuDoProjetoTests
{
    [Fact]
    public void Aparece_so_com_o_mouse_sobre_a_linha_fora_do_tab_e_com_icone_centralizado()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-botao-menu-");
        try
        {
            WpfDeTeste.ExecutarAsync(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                var coluna = (DataGridTemplateColumn)janela.Grade.Columns[1];
                var botao = (Button)coluna.CellTemplate.LoadContent();

                botao.Focusable.Should().BeFalse("pelo teclado o menu abre com a tecla de menu ou Shift+F10 na linha");
                botao.Content.Should().BeOfType<Wpf.Ui.Controls.SymbolIcon>();
                (botao.HorizontalAlignment, botao.VerticalAlignment).Should().Be((HorizontalAlignment.Center, VerticalAlignment.Center));
                (botao.HorizontalContentAlignment, botao.VerticalContentAlignment).Should().Be((HorizontalAlignment.Center, VerticalAlignment.Center));
                var gatilhos = botao.Style.Triggers.OfType<DataTrigger>().Select(g => ((Binding)g.Binding).Path.Path).ToList();
                gatilhos.Should().Equal(nameof(UIElement.IsMouseOver));
                return Task.CompletedTask;
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }
}
