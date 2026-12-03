using System.Text.Json;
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
                await EsperarAsync(() => painel.TextoFicha.Text == "Mudança 2 de 2");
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
