using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>A linha atual da grade (clique, clique direito, teclado) não pode parecer marcada: o fundo de marcada é só da caixa marcada.</summary>
public sealed class LinhaSelecionadaTests
{
    [Fact]
    public void Linha_selecionada_e_desmarcada_fica_com_o_fundo_normal_e_a_caixa_move_a_selecao()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-linha-selecionada-");
        try
        {
            // Repositórios vazios e limpos (git init) na pasta temporária: linhas sem "requer atenção", nenhum repositório real.
            foreach (var nome in new[] { "loja-core", "loja-web", "loja-dados" })
            {
                var pasta = Directory.CreateDirectory(Path.Combine(dados.FullName, "projetos", "web", nome)).FullName;
                using var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", ["init", "-q", pasta]) { UseShellExecute = false, CreateNoWindow = true })!;
                git.WaitForExit();
            }
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Path.Combine(dados.FullName, "projetos")]), new PastaDeDados(dados.FullName));
                servicos.GetRequiredService<GitStation.App.Tema.IServicoDeTema>().Iniciar();
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    foreach (var agrupar in new[] { false, true })
                    {
                        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { AgruparProjetosPorGrupo = agrupar });
                        await Conferir(janela, agrupar);
                    }
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }

    static async Task Conferir(Modulos.JanelaPrincipal.JanelaPrincipal janela, bool agrupada)
    {
        Task Ocioso() => janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
        await Ocioso();
        var marcada = ((SolidColorBrush)janela.FindResource("Tema.GradeSel")).Color;
        var hover = ((SolidColorBrush)janela.FindResource("Tema.GradeHover")).Color;
        var itens = janela.Grade.Items.OfType<ItemDeProjeto>().Where(i => !i.RequerAtencao).Take(2).ToList();
        itens.Should().HaveCount(2, "há três projetos na pasta");
        foreach (var item in itens) item.Marcado = false;
        itens[1].Marcado = true;
        janela.Grade.SelectedItem = itens[0];
        await Ocioso();

        DataGridRow Linha(ItemDeProjeto item) => (DataGridRow)janela.Grade.ItemContainerGenerator.ContainerFromItem(item);
        Color? Fundo(ItemDeProjeto item) => (Linha(item).Background as SolidColorBrush)?.Color;
        Fundo(itens[0]).Should().NotBe(marcada, $"selecionada e desmarcada não parece marcada (agrupada: {agrupada})")
            .And.NotBe(hover, "nem fica com o realce do hover sem o mouse por cima");
        (Fundo(itens[0]) ?? Colors.Transparent).A.Should().Be(0, "a linha atual fica com o fundo normal");
        Fundo(itens[1]).Should().Be(marcada, "a marcada continua com o fundo de marcada");

        // Clicar na caixa de outra linha leva a linha atual para lá; a anterior não guarda realce nenhum.
        var caixa = Visuais.Descendentes(Linha(itens[1])).OfType<CheckBox>().First();
        caixa.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
        await Ocioso();
        janela.Grade.SelectedItem.Should().BeSameAs(itens[1]);
        (Fundo(itens[0]) ?? Colors.Transparent).A.Should().Be(0);
        Fundo(itens[1]).Should().Be(marcada, "selecionada e marcada mostra que está marcada");
        foreach (var item in itens) item.Marcado = false;
        janela.Grade.SelectedItem = null;
    }
}
