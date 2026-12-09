using System.IO;
using GitStation.App.Controles;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

/// <summary>A janela de histórico chegou a abrir só com parte do conteúdo: depois da entrada, toda janela se redesenha inteira.</summary>
public sealed class RedesenhoDaJanelaTests
{
    [Fact]
    public void Janela_se_redesenha_inteira_uma_vez_depois_da_entrada()
    {
        WpfDeTeste.CarregarRecursosDoApp();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-redesenho-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = new JanelaBase(servicos.GetRequiredService<ContextoDeJanela>())
                {
                    Width = 400, Height = 300, Left = -3000, Top = 0, ShowActivated = false,
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                };
                janela.Show();

                var limite = DateTime.UtcNow.AddSeconds(10);
                while (janela.RedesenhosCompletos == 0 && DateTime.UtcNow < limite) await Task.Delay(50);

                janela.RedesenhosCompletos.Should().Be(1);
                janela.Close();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }
}
