using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Abre_diretamente_na_mudanca_que_contem_o_termo_e_realca_o_lado_correto(bool adicionada)
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                ((MenuItem)painel.FindName("ChaveUmaColuna")).IsChecked = true;
                painel.PrepararRealceDaBusca();
                var contexto = string.Join('\n', Enumerable.Range(0, 40).Select(i => $"contexto {i}"));
                var comTermo = "  CalculaVerba();";
                var semTermo = "  Atualiza();";
                var antes = $"// antes\n{contexto}\n{(adicionada ? semTermo : comTermo)}\n";
                var depois = $"// depois\n{contexto}\n{(adicionada ? comTermo : semTermo)}\n";
                var diff = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(antes), ArquivoTexto.DeTexto(depois));
                painel.Mostrar(new ArquivoAlterado("PedidoService.java", TipoAlteracao.Modificado), diff, "calculaverba");
                await EsperarAsync(() => painel.TextoFicha.Text == "Mudança 2 de 2" && painel.FichaDaBusca.Text == "Ocorrência 1 de 1");
                painel.OcorrenciaAnterior.IsEnabled.Should().BeFalse();
                painel.ProximaOcorrencia.IsEnabled.Should().BeFalse();
                var painelDoLado = adicionada ? ".modified-in-monaco-diff-editor" : ".original-in-monaco-diff-editor";
                var script = $"[...document.querySelectorAll('{painelDoLado} .gs-busca-no-diff')].map(e => e.textContent).join('')";
                string realce = "";
                for (var i = 0; i < 20 && realce.Length == 0; i++)
                {
                    realce = JsonSerializer.Deserialize<string>(await painel.AvaliarAsync(script)) ?? "";
                    if (realce.Length == 0) await Task.Delay(50);
                }
                realce.Should().Be("CalculaVerba");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Setas_da_busca_percorrem_as_ocorrencias_nos_dois_lados_sem_incluir_linhas_iguais()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                painel.PrepararRealceDaBusca();
                var contexto = string.Join('\n', Enumerable.Range(0, 40).Select(i => $"contexto {i} CalculaVerba"));
                var antes = ArquivoTexto.DeTexto($"CalculaVerba();\n{contexto}\nAntigo();\n{contexto}\nAntes();\n");
                var depois = ArquivoTexto.DeTexto($"Atualiza();\n{contexto}\nCalculaVerba() + CalculaVerba();\n{contexto}\nDepois();\n");
                var diff = new ConstrutorDiff().Construir(antes, depois);
                var arquivo = new ArquivoAlterado("PedidoService.java", TipoAlteracao.Modificado);
                painel.Mostrar(arquivo, diff, "calculaverba");
                await EsperarAsync(() => painel.FichaDaBusca.Text == "Ocorrência 1 de 3" && painel.TextoFicha.Text == "Mudança 1 de 3");

                painel.OcorrenciaAnterior.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await EsperarAsync(() => painel.FichaDaBusca.Text == "Ocorrência 3 de 3" && painel.TextoFicha.Text == "Mudança 2 de 3");
                painel.ProximaOcorrencia.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await EsperarAsync(() => painel.FichaDaBusca.Text == "Ocorrência 1 de 3" && painel.TextoFicha.Text == "Mudança 1 de 3");
                painel.ProximaOcorrencia.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await EsperarAsync(() => painel.FichaDaBusca.Text == "Ocorrência 2 de 3" && painel.TextoFicha.Text == "Mudança 2 de 3");

                painel.Navegar(1);
                await EsperarAsync(() => painel.TextoFicha.Text == "Mudança 3 de 3");
                painel.FichaDaBusca.Text.Should().Be("Ocorrência 2 de 3");

                ((MenuItem)painel.FindName("ChaveUmaColuna")).IsChecked = true;
                painel.OcorrenciaAnterior.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await EsperarAsync(() => painel.FichaDaBusca.Text == "Ocorrência 1 de 3" && painel.TextoFicha.Text == "Mudança 1 de 3");

                painel.Mostrar(arquivo, diff);
                painel.NavegacaoDaBusca.Visibility.Should().Be(Visibility.Collapsed);
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Busca_no_diff_encontra_alteracao_de_espaco_que_o_visualizador_normal_ignora()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                ((MenuItem)painel.FindName("ChaveEspacos")).IsChecked = true;
                painel.PrepararRealceDaBusca();
                var diff = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto("  CalculaVerba();\n"), ArquivoTexto.DeTexto("    CalculaVerba();\n"));
                painel.Mostrar(new ArquivoAlterado("PedidoService.java", TipoAlteracao.Modificado), diff, "CalculaVerba");
                await EsperarAsync(() => painel.TextoFicha.Text == "Mudança 1 de 1");
            }
            finally { janela.Close(); }
        });
    }
}
