using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitStation.App.Controles;
using GitStation.App.Modulos.JanelaPrincipal;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>
/// Colunas da grade de projetos: as que o usuário ocultou pelo cabeçalho continuam ocultas, e Versão só aparece quando algum projeto
/// tem de onde ler a versão. Antes, mudar as linhas detalhadas mostrava a Versão vazia e apertava a Situação.
/// </summary>
public sealed class ColunasDaGradeTests
{
    [Fact]
    public void Colunas_ocultas_e_versao_sem_fonte_ficam_escondidas_ao_mudar_o_layout()
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-colunas-");
        try
        {
            new Armazenamento<PreferenciasDaJanela>(new PastaDeDados(dados.FullName), PreferenciasDaJanela.Nome)
                .Salvar(new PreferenciasDaJanela { ColunasOcultas = ["arquivos"], MostrarPasta = false })
                .EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), new PastaDeDados(dados.FullName));
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Width = 1280;
                janela.Height = 712;
                janela.Show();
                try
                {
                    Task Ocioso() => janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
                    Visibility Coluna(string id) => janela.Grade.Columns.Single(c => PreferenciasDeColunas.GetId(c) == id).Visibility;
                    var modelo = (JanelaPrincipalViewModel)janela.DataContext;
                    await Ocioso();
                    modelo.Grade.TemFonteDeVersao.Should().BeFalse("sem projetos, não há de onde ler a versão");

                    foreach (var detalhadas in new[] { true, false })
                    {
                        servicos.GetRequiredService<IPreferenciasDeAparencia>().Alterar(p => p with { LinhasDetalhadas = detalhadas });
                        await Ocioso();
                        janela.ColunaVersao.Visibility.Should().Be(Visibility.Collapsed, $"detalhadas={detalhadas}: Versão sem fonte continua oculta");
                        Coluna("arquivos").Should().Be(Visibility.Collapsed, "o usuário ocultou Arquivos");
                        (Coluna("branch"), Coluna("situacao")).Should().Be((Visibility.Visible, Visibility.Visible));
                        janela.ColunaPasta.Visibility.Should().Be(Visibility.Collapsed, "Pasta desligada");
                        janela.Resources["Grade.PastaNaLinha"].Should().Be(Visibility.Collapsed, "e também embaixo do nome nas detalhadas");
                        janela.ColunaUltimoCommit.Visibility.Should().Be(detalhadas ? Visibility.Visible : Visibility.Collapsed);
                    }
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally
        {
            dados.Delete(recursive: true);
        }
    }
}
