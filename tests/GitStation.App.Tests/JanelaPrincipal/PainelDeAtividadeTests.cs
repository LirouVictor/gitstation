using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using GitStation.Core.Armazenamento;
using GitStation.Core.Operacoes;
using GitStation.Core.Personalizacao;
using GitStation.Core.Saida;
using Microsoft.Extensions.DependencyInjection;

namespace GitStation.App.Tests.JanelaPrincipal;

public sealed class PainelDeAtividadeTests
{
    [Fact]
    public void Abrir_log_mostra_o_lote_escolhido_do_historico_carregado_do_disco()
    {
        var pasta = Directory.CreateTempSubdirectory("gitstation-log-do-lote-");
        var dados = new PastaDeDados(pasta.FullName);
        try
        {
            var arquivo = new Armazenamento<RegistroDeAtividade[]>(dados, "atividades");
            arquivo.Salvar([Registro("segundo"), Registro("primeiro")]).EhOk.Should().BeTrue();
            new Armazenamento<PreferenciasDeAparencia>(dados, PreferenciasDeAparencia.Nome)
                .Salvar(new() { PainelDeAtividades = true }).EhOk.Should().BeTrue();

            WpfDeTeste.Executar(() =>
            {
                WpfDeTeste.CarregarRecursosDoApp();
                using var servicos = ComposicaoDoApp.Montar(ModoDeInicio.Ler([]), dados);
                servicos.GetRequiredService<SaidaDeOperacoes>().Escrever("Saída da sessão atual");
                var janela = servicos.GetRequiredService<Modulos.JanelaPrincipal.JanelaPrincipal>();
                janela.ShowActivated = false;
                janela.ShowInTaskbar = false;
                janela.WindowStartupLocation = WindowStartupLocation.Manual;
                janela.Left = -3000;
                janela.Show();
                try
                {
                    var atividade = janela.DetalhesDaAtividade;
                    atividade.Resultados.Items.Count.Should().Be(2);
                    atividade.Projetos.SelectedValue = @"C:\exemplo\primeiro";
                    atividade.Resultados.Items.Count.Should().Be(1);
                    atividade.AbrirLogDoLote.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    janela.PainelDoLogDoLote.IsVisible.Should().BeTrue();
                    var documento = janela.LogDoLote.Document;
                    new TextRange(documento.ContentStart, documento.ContentEnd).Text.Should().Contain("Log do primeiro lote")
                        .And.NotContain("Log do segundo lote").And.NotContain("Saída da sessão atual");
                    janela.VoltarDoLog.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    atividade.IsVisible.Should().BeTrue();
                    atividade.Projetos.SelectedValue.Should().Be(@"C:\exemplo\primeiro");
                    atividade.Resultados.Items.Count.Should().Be(1);
                }
                finally { janela.Close(); }
            });
        }
        finally { pasta.Delete(recursive: true); }
    }

    static RegistroDeAtividade Registro(string lote) =>
        new("Fetch", 1, 1, 0, 0, false, DateTimeOffset.Now, "== Fetch: 1 ok ==")
        {
            Linhas = [new(lote, Situacao.Ok, "Atualizado") { Caminho = @"C:\exemplo\" + lote }],
            Log = [new(DateTime.Now, $"Log do {lote} lote", TipoDeLinha.Comando)],
        };
}
