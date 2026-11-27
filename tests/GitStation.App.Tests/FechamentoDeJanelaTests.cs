using System.IO;
using GitStation.App.Controles;
using GitStation.Core.Armazenamento;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public sealed class FechamentoDeJanelaTests
{
    [Fact]
    public void Comando_fecha_janela_nao_modal_e_respeita_veto()
    {
        WpfDeTeste.Executar(() =>
        {
            var dados = Directory.CreateTempSubdirectory("gitstation-fechar-");
            try
            {
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = new JanelaComVeto(servicos.GetRequiredService<ContextoDeJanela>());
                var fechou = false;
                janela.Closed += (_, _) => fechou = true;

                janela.FecharCommand.Execute(null);
                fechou.Should().BeFalse();

                janela.Liberada = true;
                janela.FecharCommand.Execute(null);
                fechou.Should().BeTrue();
            }
            finally
            {
                dados.Delete(recursive: true);
            }
        });
    }

    sealed class JanelaComVeto(ContextoDeJanela contexto) : JanelaBase(contexto)
    {
        public bool Liberada { get; set; }

        protected override bool PodeFechar() => Liberada;
    }
}
