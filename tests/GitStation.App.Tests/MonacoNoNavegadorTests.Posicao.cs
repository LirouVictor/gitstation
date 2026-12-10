using System.Globalization;
using System.Windows.Controls;
using GitStation.App.Modulos.Diff.Monaco;
using GitStation.Core.Diff;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Diff_restaura_a_linha_do_arquivo_ao_voltar_no_mesmo_Monaco()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                ((MenuItem)painel.FindName("ChaveRecolher")).IsChecked = false;
                ModeloDiff Criar(string chave)
                {
                    string Texto(string lado) => string.Join('\n', Enumerable.Range(1, 240)
                        .Select(i => $"{chave} {i:D3} {(i % 4 == 0 ? lado : "")}"));
                    return new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(Texto("antes")), ArquivoTexto.DeTexto(Texto("depois")));
                }

                var arquivo = new ArquivoAlterado("longo.txt", TipoAlteracao.Modificado);
                var a = Criar("Projeto-A");
                painel.Mostrar(arquivo, a, chaveDaVista: "a/longo.txt");
                await EsperarAsync(() => painel.TextoFicha.Text.StartsWith("Mudança 1 de", StringComparison.Ordinal));
                await Avaliar(painel, """
                    (() => {
                        const regua = document.querySelector('.diffOverview');
                        const r = regua.getBoundingClientRect();
                        regua.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0, pointerId: 1,
                            clientX: r.left + 5, clientY: r.top + r.height * 0.62 }));
                    })()
                    """);
                var linha = await LerLinhaDoTopoAsync(painel);
                linha.Should().BeGreaterThan(80);
                painel.Limpar();
                painel.Mostrar(arquivo, Criar("Projeto-B"), chaveDaVista: "b/longo.txt");
                await EsperarAsync(() => painel.TextoFicha.Text.StartsWith("Mudança 1 de", StringComparison.Ordinal));
                (await LerLinhaDoTopoAsync(painel)).Should().BeLessThan(20);
                painel.Limpar();
                painel.Mostrar(arquivo, a, chaveDaVista: "a/longo.txt");
                (await LerLinhaDoTopoAsync(painel)).Should().Be(linha);
            }
            finally { janela.Close(); }
        });
    }

    static async Task<int> LerLinhaDoTopoAsync(PainelMonaco painel)
    {
        await Task.Delay(350);
        return int.Parse(await Avaliar(painel, """
            (() => {
                const editor = document.querySelector('.modified-in-monaco-diff-editor');
                const topo = editor.getBoundingClientRect().top;
                const numero = [...editor.querySelectorAll('.margin-view-overlays .line-numbers')]
                    .find(e => /^\d+$/.test(e.textContent) && e.getBoundingClientRect().bottom > topo);
                return Number(numero?.textContent ?? 0);
            })()
            """), CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Diff_mantem_a_linha_visivel_ao_quebrar_texto_e_redimensionar()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelMonaco());
            try
            {
                string Texto(string lado) => string.Join('\n', Enumerable.Range(1, 240)
                    .Select(i => $"Linha {i:D3} {(i % 4 == 0 ? lado : "")} {new string('x', 180)}"));
                var modelo = new ConstrutorDiff().Construir(ArquivoTexto.DeTexto(Texto("antes")), ArquivoTexto.DeTexto(Texto("depois")));
                painel.Mostrar(new ArquivoAlterado("longo.txt", TipoAlteracao.Modificado), modelo);
                await EsperarAsync(() => painel.TextoFicha.Text.StartsWith("Mudança 1 de", StringComparison.Ordinal));
                await Task.Delay(350);
                await Avaliar(painel, """
                    (() => {
                        const regua = document.querySelector('.diffOverview');
                        const r = regua.getBoundingClientRect();
                        const x = r.left + 5;
                        const y = r.top + r.height * 0.45;
                        regua.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0, pointerId: 1,
                            clientX: x, clientY: y, pageX: x, pageY: y }));
                    })()
                    """);

                async Task<int> PrimeiraLinhaAsync()
                {
                    await Task.Delay(350);
                    return int.Parse(await Avaliar(painel, """
                        (() => {
                            const editor = document.querySelector('.modified-in-monaco-diff-editor');
                            const topo = editor.getBoundingClientRect().top;
                            const numero = [...editor.querySelectorAll('.line-numbers')]
                                .find(e => /^\d+$/.test(e.textContent) && e.getBoundingClientRect().bottom > topo);
                            return Number(numero?.textContent ?? 0);
                        })()
                        """), CultureInfo.InvariantCulture);
                }

                var inicial = await PrimeiraLinhaAsync();
                inicial.Should().BeInRange(30, 150);
                ((MenuItem)painel.FindName("ChaveQuebrar")).IsChecked = true;
                (await PrimeiraLinhaAsync()).Should().BeInRange(inicial - 1, inicial + 1);
                janela.Width = 840;
                (await PrimeiraLinhaAsync()).Should().BeInRange(inicial - 1, inicial + 1);
                ((MenuItem)painel.FindName("ChaveQuebrar")).IsChecked = false;
                (await PrimeiraLinhaAsync()).Should().BeInRange(inicial - 1, inicial + 1);
            }
            finally { janela.Close(); }
        });
    }
}
