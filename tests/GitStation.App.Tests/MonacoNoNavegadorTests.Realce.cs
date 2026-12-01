using System.Text;
using System.Text.Json;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Conflito_distingue_as_alteracoes_e_pode_filtrar_os_trechos_pendentes()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoComAlteracoesComuns());
                const string seletorMargem = "#diff .gs-conflito-margem";
                const string faixaVermelha = "document.querySelectorAll('" + seletorMargem + "').length === 2";
                await EsperarNoEditorAsync(painel, faixaVermelha + " && !!document.querySelector('.gs-diff-palavra')");
                var cores = await painel.AvaliarAsync("""
                    ['.gs-diff-alterado', '.gs-diff-removido', '.gs-diff-adicionado', '.gs-conflito-lado']
                        .map(s => getComputedStyle(document.querySelector('#diff ' + s)).backgroundColor)
                    """);
                JsonSerializer.Deserialize<string[]>(cores).Should().HaveCount(4).And.OnlyHaveUniqueItems();
                (await painel.AvaliarAsync("getComputedStyle(document.querySelector('" + seletorMargem + "')).borderLeftWidth"))
                    .Should().Be("\"3px\"");

                const string exibicao = "document.querySelector('#diff').textContent.includes('remocao-isolada')";
                const string contexto = "document.querySelector('#diff').textContent.includes('contexto-4')";
                const string textoDoConflito = "document.querySelector('#diff').textContent.includes('conflito-atual')";
                painel.ChaveSoConflitos.IsChecked = true;
                await EsperarNoEditorAsync(painel, "!(" + exibicao + ") && " + contexto + " && " + textoDoConflito + " && " + faixaVermelha);
                (await painel.LinhasDoResultadoAsync()).Should().Contain("adicao-isolada", "o filtro só muda o que é exibido");

                painel.ChaveSoConflitos.IsChecked = false;
                await EsperarNoEditorAsync(painel, exibicao);
                painel.Escolher("entrando");
                await EsperarAsync(() => painel.Pendentes == 0);
                await EsperarNoEditorAsync(painel, "!document.querySelector('.gs-conflito-margem') && !!document.querySelector('.gs-diff-alterado')");
                painel.Desfazer();
                await EsperarNoEditorAsync(painel, faixaVermelha);
            }
            finally { janela.Close(); }
        });
    }

    static async Task EsperarNoEditorAsync(PainelConflitoMonaco painel, string expressao)
    {
        var limite = DateTime.UtcNow.AddSeconds(8);
        while (await painel.AvaliarAsync(expressao) != "true")
        {
            if (DateTime.UtcNow > limite) throw new TimeoutException($"O Monaco não chegou ao estado esperado: {expressao}");
            await Task.Delay(50);
        }
    }

    static ArquivoEmConflito ConflitoComAlteracoesComuns()
    {
        string[] contexto = ["contexto-1", "contexto-2", "contexto-3", "contexto-4", "contexto-5"];
        string[] atual = ["inicio", "remocao-isolada", "ancora-1", "const cor = azul", "ancora-2", ..contexto, "conflito-atual", "fim"];
        string[] entrando = ["inicio", "ancora-1", "const cor = rosa", "ancora-2", "adicao-isolada", ..contexto, "conflito-entrando", "fim"];
        string[] origem = ["inicio", "remocao-isolada", "ancora-1", "const cor = azul", "ancora-2", ..contexto, "conflito-base", "fim"];
        string[] saida = [..entrando[..^2], Marca + " atual", "conflito-atual", Meio + " base", "conflito-base",
            Separa, "conflito-entrando", Fecha + " entrando", "fim"];
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n', atual) + "\n");
        return new ArquivoEmConflito("config.txt", atual, entrando, origem, JuncaoConflito.Ler(saida), FormatoArquivo.De(bytes), new LadosConflito());
    }
}
