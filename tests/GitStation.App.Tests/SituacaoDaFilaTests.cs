using System.IO;
using System.Windows.Threading;
using GitStation.App.Modulos.CherryPick;
using GitStation.Core.Armazenamento;
using GitStation.Core.CherryPick;
using GitStation.TestKit;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests;

public class SituacaoDaFilaTests
{
    [Fact]
    public void Fila_cria_seu_modelo_fora_do_provedor_raiz()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.Executar(() =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(Path.Combine(repo.Raiz, "dados")));
            var registro = servicos.GetRequiredService<IServiceProviderIsService>();
            registro.IsService(typeof(FilaViewModel)).Should().BeFalse();
            var primeira = servicos.GetRequiredService<JanelaFila>();
            primeira.Close();
            var segunda = servicos.GetRequiredService<JanelaFila>();
            try { segunda.Modelo.Should().NotBeSameAs(primeira.Modelo); }
            finally { segunda.Close(); }
        });
    }

    [Theory]
    [InlineData("Aplicado", "aplicado", "Aplicado")]
    [InlineData("Aplicado", "aplicado com solução manual", "Aplicado com solução manual")]
    [InlineData("Conflito", "1 arquivo em conflito", "1 arquivo em conflito")]
    [InlineData("Erro", "falha ao ler o commit", "Erro: falha ao ler o commit")]
    [InlineData("Pendente", "", "Pendente")]
    public void Rotulo_e_detalhe_nao_repetem_a_palavra(string rotulo, string detalhe, string esperado) =>
        PassoDaFila.Juntar(rotulo, detalhe).Should().Be(esperado);

    [Fact]
    public void Cancelar_o_reinicio_preserva_o_commit_e_os_arquivos_em_conflito()
    {
        using var repo = RepositorioDescartavel.Criar();
        var pasta = Directory.CreateTempSubdirectory("gitstation-fila-reinicio-");
        try
        {
            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(pasta.FullName));
                var servicoDaFila = servicos.GetRequiredService<ServicoDaFila>();
                var dialogos = new DialogosFalsos { RespostaDaConfirmacao = false };
                using var modelo = ActivatorUtilities.CreateInstance<FilaViewModel>(servicos, dialogos);
                var fila = servicoDaFila.Fila;
                var item = new ItemDaFila
                {
                    Caminho = repo.Caminho, Projeto = "loja-core", Curto = "9b94f5063", Assunto = "Ajusta vendas",
                    Estado = EstadoDoItem.Conflito, Arquivos = ["pedidos.txt"],
                };
                fila.Itens.Add(item);
                fila.Estado = EstadoDaFila.Pausada;
                servicoDaFila.Salvar();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

                await modelo.TentarDeNovoAsync();

                var previa = dialogos.Previas.Should().ContainSingle().Which;
                previa.Mensagem.Should().Contain("será descartada");
                previa.Detalhes.Should().ContainSingle().Which.Should().Contain(item.Curto);
                fila.Estado.Should().Be(EstadoDaFila.Pausada);
                item.Estado.Should().Be(EstadoDoItem.Conflito);
                item.Arquivos.Should().Equal("pedidos.txt");
            });
        }
        finally { pasta.Delete(recursive: true); }
    }
}
