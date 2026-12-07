using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GitStation.App.Tema;
using GitStation.Core.Armazenamento;
using GitStation.Core.Personalizacao;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

/// <summary>Texto das células da grade de projetos: sempre um pincel do tema, para se ler no claro e no escuro.</summary>
public sealed class CoresDaGradeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Versao_usa_o_texto_fraco_do_tema_com_e_sem_grupos(bool agrupar)
    {
        var dados = Directory.CreateTempSubdirectory("gitstation-cores-grade-");
        try
        {
            // Basta a pasta .git para a descoberta por pasta: a linha aparece mesmo sem repositório de verdade.
            Directory.CreateDirectory(Path.Combine(dados.FullName, "projetos", "web", "loja-web", ".git"));
            new Armazenamento<PreferenciasDeAparencia>(new PastaDeDados(dados.FullName), PreferenciasDeAparencia.Nome)
                .Salvar(new PreferenciasDeAparencia { AgruparProjetosPorGrupo = agrupar })
                .EhOk.Should().BeTrue();

            WpfDeTeste.ExecutarAsync(async () =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler(["--projetos", Path.Combine(dados.FullName, "projetos")]), new PastaDeDados(dados.FullName));
                servicos.GetRequiredService<IServicoDeTema>().Iniciar(); // o padrão da pasta nova é o Escuro
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    // A coluna só aparece com fonte de versão configurada; aqui basta mostrá-la.
                    janela.ColunaVersao.Visibility = Visibility.Visible;
                    await janela.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                    var celula = Controles.Visuais.Descendentes(janela.Grade).OfType<DataGridCell>().First(c => c.Column == janela.ColunaVersao);
                    var texto = Controles.Visuais.Descendentes(celula).OfType<TextBlock>().Single();
                    // O mesmo pincel do recurso (DynamicResource): troca junto com o tema. Antes a célula herdava o preto do
                    // estilo de sistema do Expander do grupo (#000 no escuro).
                    texto.Foreground.Should().BeSameAs(janela.FindResource("Tema.TextoFraco"));
                    // O que a linha herda (o texto de colunas sem cor própria) é o da grade, também dentro do grupo.
                    celula.Foreground.Should().BeSameAs(janela.Grade.Foreground);
                    var tema = servicos.GetRequiredService<IServicoDeTema>().Atual;
                    ((SolidColorBrush)texto.Foreground).Color.Should().Be(tema[PapelDeCor.TextoFraco]);
                    Contraste.Razao(tema[PapelDeCor.TextoFraco], tema[PapelDeCor.Painel]).Should().BeGreaterThanOrEqualTo(Contraste.TextoNormal);
                }
                finally
                {
                    janela.Close();
                }
            });
        }
        finally { dados.Delete(recursive: true); }
    }
}
