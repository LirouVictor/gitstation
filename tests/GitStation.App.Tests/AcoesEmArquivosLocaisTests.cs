using System.IO;
using GitStation.App.Modulos.Diff;
using GitStation.Core.Diff;
using GitStation.TestKit;

namespace GitStation.App.Tests;

public sealed class AcoesEmArquivosLocaisTests
{
    [Fact]
    public async Task Descarte_restaura_rastreados_e_manda_novos_para_a_lixeira_numa_ida_so()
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

        (await alvos.ExecutarAsync(marcados, dialogos, Mover)).Should().BeFalse();
        movidos.Should().BeEmpty();
        dialogos.RespostaDaConfirmacao = true;
        (await alvos.ExecutarAsync(marcados, dialogos, Mover)).Should().BeTrue();

        movidos.Should().BeEquivalentTo(["um.png", "dois.png"]);
        chamadas.Should().Be(1, "a Lixeira recebe todos os arquivos numa única operação");
        File.ReadAllText(Path.Combine(repo.Caminho, "README.md")).Should().NotBe("editado", "o rastreado volta ao último commit");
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

            (await new AcoesEmArquivosLocais(diffs).ExecutarAsync(marcados, dialogos, Mover)).Should().BeTrue();
            (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => a.Caminho).Should().Equal("b.txt", "c.txt");
            dialogos.Informacoes.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task Confirmacao_separa_o_que_volta_ao_commit_do_que_vai_para_a_lixeira()
    {
        using var repo = RepositorioDescartavel.Criar();
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "editado");
        File.WriteAllText(Path.Combine(repo.Caminho, "novo.png"), "novo");
        var diffs = new ServicoDiff(GitDeTeste.Criar());
        var marcados = (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => new AlvoDeArquivoLocal(repo.Caminho, a)).ToArray();
        var dialogos = new DialogosFalsos { RespostaDaConfirmacao = false };

        (await new AcoesEmArquivosLocais(diffs).ExecutarAsync(marcados, dialogos, _ => throw new InvalidOperationException())).Should().BeFalse();

        var texto = dialogos.Previas.Should().ContainSingle().Subject.Mensagem;
        texto.IndexOf("README.md", StringComparison.Ordinal).Should().BeLessThan(texto.IndexOf("novo.png", StringComparison.Ordinal));
        texto.Split("\n\n").Should().HaveCount(2, "um bloco por destino, cada um com a sua lista");
        repo.Rodar("status", "--porcelain").Should().Contain("novo.png").And.Contain("README.md");
    }

    [Fact]
    public async Task So_rastreados_marcados_nao_falam_de_lixeira()
    {
        using var repo = RepositorioDescartavel.Criar();
        repo.Commitar("outro.txt", "original\n", "Arquivo rastreado");
        File.WriteAllText(Path.Combine(repo.Caminho, "README.md"), "editado");
        File.WriteAllText(Path.Combine(repo.Caminho, "outro.txt"), "editado");
        repo.Rodar("add", "README.md");
        var diffs = new ServicoDiff(GitDeTeste.Criar());
        var marcados = (await diffs.ListarAsync(repo.Caminho)).Valor.Select(a => new AlvoDeArquivoLocal(repo.Caminho, a)).ToArray();
        var dialogos = new DialogosFalsos();

        (await new AcoesEmArquivosLocais(diffs).ExecutarAsync(marcados, dialogos, _ => throw new InvalidOperationException())).Should().BeTrue();
        repo.Rodar("status", "--porcelain").Should().BeEmpty();
        dialogos.Previas.Should().ContainSingle().Which.Mensagem.Split("\n\n").Should().ContainSingle();
    }
}
