using System.Windows.Controls;
using GitStation.App.Modulos.Diff;
using GitStation.App.Modulos.Diff.Texto;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed class SintaxeDoDiffTests
{
    [Fact]
    public void Sintaxe_java_preserva_comentario_iniciado_em_trecho_recolhido()
    {
        WpfDeTeste.Executar(() =>
        {
            var linhas = new LinhasDoPainel { Itens = [new("…", 0, TipoLinha.Dobra), new("class Comentario", 3, TipoLinha.Adicionada),
                new("class Visivel {}", 5, TipoLinha.Igual)] };
            using var sintaxe = new SintaxeDoDiff(linhas, new CoresDiff(new Border()));
            sintaxe.Configurar(["/* início", "linha intermediária", "class Comentario", "*/", "class Visivel {}"],
                SintaxeDoDiff.Resolver("App.java", "Automática"), TemaDeSintaxe.Catppuccin);

            sintaxe.RealcarLinhaOriginal(1).Should().BeNull();
            sintaxe.RealcarLinhaOriginal(2)!.Sections.Should().Contain(s => s.Color.Name == "Comment");
            sintaxe.RealcarLinhaOriginal(3)!.Sections.Should().Contain(s => s.Color.Name == "Keyword");
        });
    }

    [Fact]
    public async Task Arquivo_de_vinte_mil_linhas_publica_sintaxe_na_thread_da_tela()
    {
        var pronto = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SintaxeDoDiff? sintaxe = null;
        WpfDeTeste.Executar(() =>
        {
            var linhas = new LinhasDoPainel { Itens = [new("class Exemplo {}", 20000, TipoLinha.Igual)] };
            sintaxe = new(linhas, new CoresDiff(new Border()), () => pronto.TrySetResult());
            sintaxe.Configurar(Enumerable.Repeat("class Exemplo {}", 20000).ToArray(),
                SintaxeDoDiff.Resolver("a.java", "Automática"), TemaDeSintaxe.Automatico);
        });
        try
        {
            await pronto.Task.WaitAsync(TimeSpan.FromSeconds(30));
            WpfDeTeste.Executar(() => sintaxe!.RealcarLinhaOriginal(1)!.Sections.Should().Contain(s => s.Color.Name == "Keyword"));
        }
        finally { WpfDeTeste.Executar(() => sintaxe?.Dispose()); }
    }

    [Fact]
    public void Detecta_pom_como_xml_e_permite_desligar_o_realce()
    {
        WpfDeTeste.Executar(() =>
        {
            SintaxeDoDiff.Resolver("pom.xml", "Automática")!.Name.Should().Be("XML");
            SintaxeDoDiff.Resolver("pom.xml", "Texto simples").Should().BeNull();
            SintaxeDoDiff.Resolver("README.ext-inexistente", "Automática").Should().BeNull();
        });
    }
}
