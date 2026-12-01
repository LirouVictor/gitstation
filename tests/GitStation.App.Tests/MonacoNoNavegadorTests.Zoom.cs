using System.Text.Json;
using GitStation.App.Modulos.Diff.Monaco;

namespace GitStation.App.Tests;

public sealed partial class MonacoNoNavegadorTests
{
    [Fact]
    public void Zoom_com_tecla_e_roda_muda_a_fonte_dos_tres_editores_sem_escalar_a_pagina()
    {
        if (SemNavegador()) return;
        Rodar(async () =>
        {
            var (janela, painel) = await AbrirAsync(new PainelConflitoMonaco());
            try
            {
                painel.Mostrar(ConflitoDeDoisTrechos());
                await EsperarAsync(() => painel.Pendentes == 2);
                const string fontes = "Array.from(document.querySelectorAll('#diff .view-lines, #resultado .view-lines'), e => parseFloat(getComputedStyle(e).fontSize))";
                async Task<double[]> Tamanhos() => JsonSerializer.Deserialize<double[]>(await painel.AvaliarAsync(fontes))!;
                var inicial = await Tamanhos();
                inicial.Should().HaveCount(3);
                var altura = await painel.AvaliarAsync("window.innerHeight");
                Task<string> Tecla(string tecla) => painel.AvaliarAsync($"window.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{tecla}', ctrlKey: true, cancelable: true }}))");

                (await Tecla("+")).Should().Be("false");
                (await Tamanhos()).Should().Equal(inicial.Select(tamanho => tamanho + 1));
                (await painel.AvaliarAsync("""
                    document.querySelector('#resultado').dispatchEvent(new WheelEvent('wheel', { deltaY: -120, ctrlKey: true, bubbles: true, cancelable: true }))
                    """)).Should().Be("false");
                (await Tamanhos()).Should().Equal(inicial.Select(tamanho => tamanho + 2));
                (await Tecla("-")).Should().Be("false");
                (await Tamanhos()).Should().Equal(inicial.Select(tamanho => tamanho + 1));
                await Tecla("0");
                (await Tamanhos()).Should().Equal(inicial);
                (await painel.AvaliarAsync("window.innerHeight")).Should().Be(altura);
            }
            finally { janela.Close(); }
        });
    }
}
