using System.IO;
using System.Windows;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed class DescartarNoDiffTests
{
    [Fact]
    public void Descarte_no_diff_resolve_conflito_de_stash_sem_remover_a_entrada()
    {
        using var repo = RepositorioDescartavel.Criar();
        var caminho = Path.Combine(repo.Caminho, "README.md");
        File.WriteAllText(caminho, "stash\n");
        repo.Rodar("stash", "push");
        repo.Commitar("README.md", "atual\n", "mudança local");
        Action aplicar = () => repo.Rodar("stash", "apply");
        aplicar.Should().Throw<InvalidOperationException>();

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).Criar(repo.Caminho, "README.md");
            janela.ShowActivated = janela.ShowInTaskbar = false;
            using var tempo = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try
            {
                janela.Show();
                while (janela.ListaDeArquivos.Selecionado is null) await Task.Delay(20, tempo.Token);
                var arquivo = janela.ListaDeArquivos.Selecionado;
                arquivo.Tipo.Should().Be(TipoAlteracao.EmConflito);
                await janela.DescartarAsync([arquivo], new DialogosFalsos());
                janela.ListaDeArquivos.Total.Should().Be(0);
            }
            finally { janela.Close(); }
        });
        repo.Rodar("status", "--porcelain").Should().BeEmpty();
        repo.Rodar("stash", "list").Should().NotBeEmpty();
        File.ReadAllText(caminho).Should().Be("atual\n");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Descarte_tira_a_previa_anterior_e_seleciona_um_arquivo_que_ainda_esta_alterado(bool sobrou)
    {
        using var repo = RepositorioDescartavel.Criar();
        var caminho = Path.Combine(repo.Caminho, "README.md");
        File.AppendAllText(caminho, "edição descartável\n");
        if (sobrou) File.WriteAllBytes(Path.Combine(repo.Caminho, "restante.bin"), [1, 0, 2]);

        WpfDeTeste.ExecutarAsync(async () =>
        {
            WpfDeTeste.CarregarRecursosDoApp();
            var janela = new JanelaDiff.Fabrica(new ServicoDiff(GitDeTeste.Criar())).Criar(repo.Caminho, "README.md");
            janela.ShowActivated = janela.ShowInTaskbar = false;
            using var tempo = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try
            {
                janela.Show();
                while (janela.ListaDeArquivos.Selecionado?.Caminho != "README.md") await Task.Delay(20, tempo.Token);
                var arquivo = janela.ListaDeArquivos.Selecionado!;
                await janela.DescartarAsync([arquivo], new DialogosFalsos());
                janela.ListaDeArquivos.Total.Should().Be(sobrou ? 1 : 0);
                if (sobrou)
                {
                    janela.ListaDeArquivos.Selecionado!.Caminho.Should().Be("restante.bin");
                    while (janela.Previa.Mensagem != PainelPrevia.Motivo(SemTexto.Binario)) await Task.Delay(20, tempo.Token);
                }
                else
                {
                    janela.ListaDeArquivos.Selecionado.Should().BeNull();
                    janela.Previa.Mensagem.Should().Be("Nenhum arquivo alterado neste escopo.");
                }
                janela.Monaco.Arquivo.Should().BeNull();
                janela.Monaco.Visibility.Should().Be(Visibility.Collapsed);
                File.ReadAllText(caminho).Should().NotContain("edição descartável");
            }
            finally { janela.Close(); }
        });
    }
}
