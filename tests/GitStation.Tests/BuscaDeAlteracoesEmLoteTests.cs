using GitStation.Core.Historico;

namespace GitStation.Tests;

public sealed class BuscaDeAlteracoesEmLoteTests
{
    [Fact]
    public async Task Entrega_repositorio_rapido_antes_do_lento_e_cancela_o_lento()
    {
        var git = new GitComEspera();
        var busca = new BuscaDeAlteracoes(git);
        using var cancelar = new CancellationTokenSource();
        var entregue = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Projeto[] projetos = [new("Lento", "lento"), new("Rápido", "rapido")];
        var consulta = busca.BuscarProjetosAsync(projetos, new("", "termo", null), (projeto, _) =>
        {
            entregue.TrySetResult(projeto.Nome);
            return Task.CompletedTask;
        }, cancelar.Token);

        try
        {
            await git.IniciouLento.Task.WaitAsync(TimeSpan.FromSeconds(5));
            (await entregue.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Rápido");
            consulta.IsCompleted.Should().BeFalse();
        }
        finally { await cancelar.CancelAsync(); }

        var concluir = () => consulta.WaitAsync(TimeSpan.FromSeconds(5));
        await concluir.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Limita_arquivos_mesmo_se_saem_do_mesmo_commit()
    {
        var arquivos = string.Join('\0', Enumerable.Range(0, 501).Select(i => $"src/arquivo{i}.txt"));
        var resultado = BuscaDeAlteracoes.Interpretar($"\0hash\01770000000\0Assunto\0\n{arquivos}\0");
        resultado.Truncada.Should().BeTrue();
        resultado.Itens.Should().HaveCount(500);
    }

    sealed class GitComEspera : IGit
    {
        public TaskCompletionSource IniciouLento { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            throw new NotSupportedException();

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Repositorio == "lento")
            {
                IniciouLento.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancelar);
            }
            return Resultado.Ok(new SaidaProcesso(0, [], [], TimeSpan.Zero));
        }
    }
}
