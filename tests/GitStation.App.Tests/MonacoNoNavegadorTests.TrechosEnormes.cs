using System.Globalization;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

// O worker do Monaco calcula os detalhes de um arquivo por vez, e o diff só aparece depois dele. Um trecho enorme não pode
// segurar o próprio arquivo, tirar o detalhe das mudanças pequenas nem travar o arquivo aberto em seguida.
public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Linha_alterada_encostada_em_milhares_de_novas_mantem_o_destaque_das_mudancas_pequenas()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                var iguais = LinhasSinteticas(0, 300);
                string[] antes = [.. iguais[..^1], "última antiga"];
                string[] depois = [.. iguais.Select((l, i) => i % 100 == 7 ? l.Replace("valor", "total", StringComparison.Ordinal) : l), .. LinhasSinteticas(1000, 3000)];

                painel.Mostrar(new ArquivoAlterado("cresceu.txt", TipoAlteracao.Modificado), Comparar(antes, depois));
                await EsperarAsync(() => painel.TextoFicha.Text is "4 mudanças" or "Mudança 1 de 4");

                // A primeira mudança está na tela: só a palavra trocada fica destacada, não a linha inteira.
                (await TextoDestacadoAsync(painel, "original", "char-delete")).Should().Be("\"valor\"");
                (await TextoDestacadoAsync(painel, "modified", "char-insert")).Should().Be("\"total\"");
            }
            finally { janela.Close(); }
        });
    }

    [Fact]
    public void Trocar_de_arquivo_ou_fechar_durante_um_calculo_longo_nao_trava_o_arquivo_seguinte()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                // Milhares de linhas trocadas por outras sem nenhuma em comum: dezenas de segundos de cálculo.
                var demorado = Comparar(LinhasSinteticas(0, 6000), LinhasSinteticas(100_000, 6000));
                var pequeno = Comparar(["a", "b"], ["a", "B"]);
                foreach (var nome in new[] { "um.txt", "dois.txt" })
                {
                    painel.Mostrar(new ArquivoAlterado("demorado.txt", TipoAlteracao.Modificado), demorado);
                    await Task.Delay(1500);
                    painel.TextoFicha.Text.Should().NotStartWith("1 ").And.NotStartWith("Mudança", "o cálculo do arquivo demorado ainda não terminou");
                    painel.Mostrar(new ArquivoAlterado(nome, TipoAlteracao.Modificado), pequeno);
                    await EsperarAsync(() => painel.TextoFicha.Text is "1 mudança" or "Mudança 1 de 1");
                    (await TextoDestacadoAsync(painel, "modified", "char-insert")).Should().Be("\"B\"");
                }
                painel.Mostrar(new ArquivoAlterado("demorado.txt", TipoAlteracao.Modificado), demorado);
                await Task.Delay(700);
            }
            finally { janela.Close(); }
            await Task.Delay(300);
        });
    }

    static ModeloDiff Comparar(string[] antes, string[] depois) => new ConstrutorDiff().Construir(
        ArquivoTexto.DeTexto(string.Join('\n', antes) + "\n"), ArquivoTexto.DeTexto(string.Join('\n', depois) + "\n"));

    static string[] LinhasSinteticas(int inicio, int quantas)
    {
        var r = new Random(29 + inicio);
        return [.. Enumerable.Range(inicio, quantas).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i:D6} valor {r.NextInt64():x16}{r.NextInt64():x16} fim"))];
    }

    /// <summary>O texto do primeiro destaque de caracteres visível de um lado, como JSON; espera o Monaco desenhar.</summary>
    static async Task<string> TextoDestacadoAsync(PainelMonaco painel, string lado, string classe)
    {
        // O destaque é uma camada por baixo do texto: acha as letras pela posição dele.
        var script = $$"""
            (() => {
              const raiz = document.querySelector('.{{lado}}-in-monaco-diff-editor');
              const marca = raiz?.querySelector('.view-overlays .{{classe}}');
              if (!marca) return null;
              const m = marca.getBoundingClientRect();
              const linha = [...raiz.querySelectorAll('.view-line')].find(l => Math.abs(l.getBoundingClientRect().top - m.top) < 4);
              if (!linha) return null;
              let texto = '';
              const nos = document.createTreeWalker(linha, NodeFilter.SHOW_TEXT);
              for (let no = nos.nextNode(); no; no = nos.nextNode())
                for (let i = 0; i < no.length; i++) {
                  const faixa = document.createRange();
                  faixa.setStart(no, i);
                  faixa.setEnd(no, i + 1);
                  const c = faixa.getBoundingClientRect();
                  if (c.left + c.width / 2 > m.left && c.left + c.width / 2 < m.right) texto += no.data[i];
                }
              return texto;
            })()
            """;
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var texto = await painel.AvaliarAsync(script);
            if (texto != "null" || DateTime.UtcNow > limite) return texto;
            await Task.Delay(50);
        }
    }
}
