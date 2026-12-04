using System.IO;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed class AcoesEmArquivosLocaisTests
{
    [Fact]
    public async Task Exclusao_em_lote_valida_cada_arquivo_e_preserva_rastreados()
    {
        using var repo = RepositorioDescartavel.Criar();
        var diffs = new ServicoDiff(GitDeTeste.Criar());
        var alvos = new AcoesEmArquivosLocais(diffs);
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "editado");
        foreach (var nome in new[] { "um.png", "dois.png", "mudou.png" })
            File.WriteAllText(Path.Combine(repo.Caminho, nome), "novo");
        var marcados = (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => new AlvoDeArquivoLocal(repo.Caminho, a)).ToArray();
        repo.Rodar("add", "mudou.png");
        var dialogos = new DialogosFalsos { RespostaDaConfirmacao = false };
        var movidos = new List<string>();
        var chamadas = 0;
        void Mover(IReadOnlyList<string> caminhos)
        {
            chamadas++;
            foreach (var caminho in caminhos) { movidos.Add(Path.GetFileName(caminho)); File.Delete(caminho); }
        }

        (await alvos.ExecutarAsync(marcados, true, dialogos, Mover)).Should().BeFalse();
        movidos.Should().BeEmpty();
        dialogos.RespostaDaConfirmacao = true;
        (await alvos.ExecutarAsync(marcados, true, dialogos, Mover)).Should().BeTrue();

        movidos.Should().BeEquivalentTo(["um.png", "dois.png"]);
        chamadas.Should().Be(1, "a Lixeira recebe todos os arquivos numa única operação");
        File.ReadAllText(Path.Combine(repo.Caminho, "README.md")).Should().Be("editado");
        File.Exists(Path.Combine(repo.Caminho, "mudou.png")).Should().BeTrue();
        dialogos.Informacoes.Should().ContainSingle().Which.Mensagem.Should().Contain("mudou.png");
        dialogos.Previas.Should().HaveCount(2);
    }

    [Fact]
    public void Exclusao_envia_para_lixeira_fora_da_tela_e_conclui_apos_cancelamento()
    {
        using var repo = RepositorioDescartavel.Criar();
        WpfDeTeste.ExecutarAsync(async () =>
        {
            foreach (var nome in new[] { "a.txt", "b.txt", "c.txt" })
                File.WriteAllText(Path.Combine(repo.Caminho, nome), "novo");
            var diffs = new ServicoDiff(GitDeTeste.Criar());
            var marcados = (await diffs.ListarAsync(repo.Caminho)).Valor
                .Select(a => new AlvoDeArquivoLocal(repo.Caminho, a)).ToArray();
            var dialogos = new DialogosFalsos { RespostaDaConfirmacao = true };
            var tela = System.Windows.Threading.Dispatcher.CurrentDispatcher;

            // O Windows cancela no meio: o que já foi para a Lixeira sai da lista e o resto fica.
            void Mover(IReadOnlyList<string> caminhos)
            {
                tela.CheckAccess().Should().BeFalse();
                caminhos.Select(Path.GetFileName).Should().Equal("a.txt", "b.txt", "c.txt");
                File.Delete(caminhos[0]);
                throw new OperationCanceledException();
            }

            (await new AcoesEmArquivosLocais(diffs).ExecutarAsync(marcados, true, dialogos, Mover)).Should().BeTrue();
            (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => a.Caminho).Should().Equal("b.txt", "c.txt");
            dialogos.Informacoes.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task Descarte_em_lote_restaura_rastreados_sem_excluir_arquivo_novo()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("outro.txt", "original\n", "Arquivo rastreado");
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "editado");
        File.WriteAllText(Path.Combine(repo.Caminho, "outro.txt"), "editado");
        File.WriteAllText(Path.Combine(repo.Caminho, "novo.png"), "novo");
        repo.Rodar("add", "README.md");
        var diffs = new ServicoDiff(GitDeTeste.Criar());
        var marcados = (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => new AlvoDeArquivoLocal(repo.Caminho, a)).ToArray();
        var dialogos = new DialogosFalsos();

        (await new AcoesEmArquivosLocais(diffs).ExecutarAsync(marcados, false, dialogos, _ => throw new InvalidOperationException())).Should().BeTrue();
        repo.Rodar("status", "--porcelain").Should().Be("?? novo.png");
        dialogos.Previas.Should().ContainSingle();
    }
}
