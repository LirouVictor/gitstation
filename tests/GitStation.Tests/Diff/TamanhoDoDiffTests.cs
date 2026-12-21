namespace GitStation.Tests.Diff;

public sealed class TamanhoDoDiffTests
{
    [Fact]
    public async Task Blob_acima_do_limite_e_recusado_sem_ler_nenhum_dos_lados()
    {
        using var repo = RepositorioDescartavel.Criar();
        const string arquivo = "arquivo grande.txt";
        repo.Commitar(arquivo, "base\n", "Base");
        var antes = repo.Rodar("rev-parse", "HEAD");
        using (var stream = File.Create(Path.Combine(repo.Caminho, arquivo)))
            stream.SetLength(32L * 1024 * 1024 + 1);
        repo.Rodar("add", "--", arquivo);
        repo.Rodar("commit", "-m", "Arquivo grande");
        var depois = repo.Rodar("rev-parse", "HEAD");
        var git = new GitComLeituraDeBlobProibida(GitDeTeste.Criar());

        var diff = await new ServicoDiff(git).MontarRevisoesAsync(repo.Caminho,
            new(arquivo, TipoAlteracao.Modificado), new(depois, antes));

        diff.Valor.Motivo.Should().Be(SemTexto.MuitoGrande);
    }

    sealed class GitComLeituraDeBlobProibida(IGit interno) : IGit
    {
        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default)
        {
            args.Argumentos.Take(2).SequenceEqual(["cat-file", "--batch"]).Should().BeFalse();
            return interno.ExecutarBrutoAsync(args, cancelar);
        }

        public Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            args.Argumentos.Take(2).SequenceEqual(["cat-file", "blob"]).Should().BeFalse();
            return interno.ExecutarAsync(args, cancelar);
        }
    }
}
