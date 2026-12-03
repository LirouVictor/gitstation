using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Controles;
using GitStation.App.Modulos.CherryPick;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Armazenamento;
using GitStation.Core.Diff;
using GitStation.Core.Projetos;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class JanelaBuscaDeAlteracoesTests
{
    [Fact]
    public void Resultado_com_nome_anterior_abre_o_diff_do_renome_sem_esconder_arquivo_recriado()
    {
        var renome = new ArquivoAlterado("novo.cs", TipoAlteracao.Renomeado, "antigo.cs");
        var recriado = new ArquivoAlterado("antigo.cs", TipoAlteracao.Novo);
        JanelaDiff.SelecionarArquivoDaRevisao([renome], "antigo.cs").Should().Equal(renome);
        JanelaDiff.SelecionarArquivoDaRevisao([renome, recriado], "antigo.cs").Should().Equal(recriado);
    }

    [Fact]
    public void Busca_nos_projetos_recebidos_e_permite_abrir_apenas_resultados_com_arquivo()
    {
        using var primeiro = RepositorioDescartavel.Criar();
        using var segundo = RepositorioDescartavel.Criar();
        primeiro.Commitar("src/PedidoService.java", "CalculaVerba();\n", "Adiciona cálculo");
        primeiro.Rodar("branch", "feature/VENDAS-ui");
        segundo.Commitar("ui/PedidoService.java", "Financeiro();\n", "Sem a chamada pedida");
        var dados = Directory.CreateTempSubdirectory("gitstation-busca-alteracoes-");
        try
        {
            WpfDeTeste.CarregarRecursosDoApp();
            WpfDeTeste.ExecutarAsync(async () =>
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<JanelaBuscaDeAlteracoes>();
                Projeto[] projetos = [primeiro.ComoProjeto("backend"), segundo.ComoProjeto("frontend")];
                janela.Receber(projetos);
                (janela.Left, janela.ShowActivated, janela.ShowInTaskbar, janela.WindowStartupLocation) = (-3000, false, false, WindowStartupLocation.Manual);
                janela.Show();
                try
                {
                    var buscar = (Button)janela.FindName("Buscar");
                    var verDiff = (Pilula)janela.FindName("VerDiff");
                    var lista = (ListBox)janela.FindName("Resultados");
                    buscar.IsEnabled.Should().BeFalse();
                    var arquivo = (CampoComSugestoes)janela.FindName("Arquivo");
                    arquivo.ItemsSource.Should().BeNull();
                    var campoDoArquivo = Visuais.Descendentes(arquivo).OfType<TextBox>().Single();
                    campoDoArquivo.Text = "PedidoService";
                    for (var i = 0; i < 200 && arquivo.ItemsSource is null; i++) await Task.Delay(25);
                    arquivo.ItemsSource.Should().NotBeNull();
                    arquivo.ItemsSource!.Cast<string>().Should().Contain(["src/PedidoService.java", "ui/PedidoService.java"]);
                    ((TextBox)janela.FindName("Texto")).Text = "CalculaVerba";
                    ((ComboBox)janela.FindName("Escopo")).SelectedIndex = 2;
                    ((TextBox)janela.FindName("NomeDaBranch")).Text = "VENDAS";
                    ((ComboBox)janela.FindName("Periodo")).SelectedIndex = 3;
                    ((DatePicker)janela.FindName("DataInicial")).SelectedDate = DateTime.Today.AddDays(-1);
                    ((DatePicker)janela.FindName("DataFinal")).SelectedDate = DateTime.Today;
                    buscar.IsEnabled.Should().BeTrue();
                    var filtro = janela.ObterFiltro();
                    filtro.EhOk.Should().BeTrue(filtro.ToString());
                    filtro.Valor.Ate!.Value.LocalDateTime.Date.Should().Be(DateTime.Today);
                    filtro.Valor.NomeDeBranch.Should().Be("VENDAS");
                    await janela.BuscarAsync();
                    var status = (TextBlock)janela.FindName("Estado");
                    var linha = lista.Items.Cast<LinhaDeBuscaDeAlteracoes>().Should().ContainSingle(status.Text).Subject;
                    linha.Projeto.Nome.Should().Be("backend");
                    linha.Alteracao!.Caminho.Should().Be("src/PedidoService.java");
                    verDiff.IsEnabled.Should().BeFalse();
                    lista.SelectedIndex = 0;
                    verDiff.IsEnabled.Should().BeTrue();
                    status.Text.Should().Contain("2/2 projetos");
                    ((DatePicker)janela.FindName("DataInicial")).SelectedDate = DateTime.Today.AddDays(1);
                    janela.ObterFiltro().EhOk.Should().BeFalse();
                }
                finally { janela.Close(); }
            });
        }
        finally { dados.Delete(recursive: true); }
    }

}
