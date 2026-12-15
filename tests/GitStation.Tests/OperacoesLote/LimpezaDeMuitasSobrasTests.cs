using System.Diagnostics;
using System.Globalization;
using System.Text;
using GitStation.Core.Operacoes.Excluir;
using GitStation.Core.Operacoes.Limpeza;
using GitStation.Tests.NucleoGit;

namespace GitStation.Tests.OperacoesLote;

/// <summary>
/// Centenas de branches com upstream apagado (o caso de quem não apaga as locais depois do merge): a prévia da limpeza tinha
/// um rev-list por branch contra todas as refs e levava minutos com a CPU cheia.
/// </summary>
public sealed class LimpezaDeMuitasSobrasTests : NucleoGitBase
{
    [Fact]
    public async Task Previa_de_300_sobras_sai_em_poucos_segundos_e_so_desmarca_quem_tem_commit_so_nela()
    {
        var main = Repo.Rodar("rev-parse", "HEAD");
        var fluxo = new StringBuilder();
        var config = new StringBuilder();
        for (var i = 0; i < 150; i++)
        {
            // Commit só nela: fica desmarcada.
            fluxo.Append(CultureInfo.InvariantCulture, $"commit refs/heads/so/{i:000}\ncommitter T <t@t> 1700000000 +0000\ndata 4\nso{i % 10}\nfrom {main}\nM 644 inline f{i}.txt\ndata 2\nx\n\n");
            config.Append(CultureInfo.InvariantCulture, $"[branch \"so/{i:000}\"]\n\tremote = origin\n\tmerge = refs/heads/so/{i:000}\n");
        }
        for (var i = 0; i < 120; i++)
        {
            fluxo.Append(CultureInfo.InvariantCulture, $"reset refs/heads/ok/{i:000}\nfrom {main}\n\n");
            config.Append(CultureInfo.InvariantCulture, $"[branch \"ok/{i:000}\"]\n\tremote = origin\n\tmerge = refs/heads/ok/{i:000}\n");
        }
        // Dois que apontam para o mesmo commit exclusivo: nenhum dos dois é o único a tê-lo.
        fluxo.Append("reset refs/heads/par/a\nfrom refs/heads/so/000\n\nreset refs/heads/par/b\nfrom refs/heads/so/000\n\n");
        config.Append("[branch \"par/a\"]\n\tremote = origin\n\tmerge = refs/heads/par/a\n[branch \"par/b\"]\n\tremote = origin\n\tmerge = refs/heads/par/b\n");
        for (var i = 0; i < 30; i++)
            fluxo.Append(CultureInfo.InvariantCulture, $"reset refs/heads/backup/reset-20250101-1010{i:00}-abcd{i:0000}\nfrom {(i < 10 ? $"refs/heads/so/{100 + i:000}" : main)}\n\n");
        FastImport(fluxo.ToString());
        File.AppendAllText(Path.Combine(Repo.Caminho, ".git", "config"), config.ToString());

        var limpeza = new LimpezaEmLote(Projetos, Dialogos, Progresso, GitExec, Consultas, new ExclusorDeRefs(GitExec, Consultas, RegrasDeProtecao.Padrao), RegrasDeProtecao.Padrao);
        var relogio = Stopwatch.StartNew();
        var previa = await limpeza.ListarAsync([Projeto], new OpcoesDeLimpeza(Mescladas: false) { UpstreamSumiu = true, BackupsAntigos = true });
        relogio.Stop();
        Console.WriteLine($"Prévia de {previa.Itens.Count} itens em {relogio.ElapsedMilliseconds} ms");

        previa.Itens.Should().HaveCount(302);
        var desmarcadas = previa.Itens.Where(i => !i.MarcarPadrao).Select(i => i.Alvo.Nome).ToHashSet();
        // so/000 divide o commit com par/a e par/b; so/100..109 com o backup que aponta para elas.
        desmarcadas.Should().BeEquivalentTo(Enumerable.Range(1, 149).Where(i => i is < 100 or > 109).Select(i => $"so/{i:000}"));
        relogio.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8), "com centenas de branches a prévia não pode travar o app");
    }

    void FastImport(string fluxo)
    {
        var info = new ProcessStartInfo("git", "fast-import --quiet") { WorkingDirectory = Repo.Caminho, RedirectStandardInput = true, UseShellExecute = false };
        using var processo = Process.Start(info)!;
        processo.StandardInput.Write(fluxo.Replace("\r\n", "\n", StringComparison.Ordinal));
        processo.StandardInput.Close();
        processo.WaitForExit();
        processo.ExitCode.Should().Be(0);
    }
}
