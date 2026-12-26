using System.Globalization;
using System.Text;
using GitStation.Core;
using GitStation.Core.Processos;
using GitStation.Core.Repos;
using GitStation.TestKit;

namespace GitStation.App.Tests;

/// <summary>Repositório volumoso e Git instrumentado dos testes de paginação.</summary>
public sealed partial class PainelDeHistoricoTests
{
    static async Task ImportarPaginacaoAsync(string repo, IGit git, int total, bool comMerge = false, int anterior = 0)
    {
        var entrada = new StringBuilder();
        for (var i = anterior; i < anterior + total; i++)
        {
            if (comMerge && i == 302)
                AcrescentarCommit(entrada, "lateral", i, origem: ":302");
            AcrescentarCommit(entrada, "volume", i, marca: i + 1,
                origem: i == anterior && anterior > 0 ? "refs/heads/volume^0" : null,
                merge: comMerge && i == 305 ? "refs/heads/lateral" : null);
        }

        await RodarPaginacaoAsync(git, Git.Em(repo).Comando("fast-import").Opcao("--quiet")
            .ComEntrada(Encoding.UTF8.GetBytes(entrada.ToString())));
    }

    static void AcrescentarCommit(StringBuilder entrada, string branch, int indice, int? marca = null,
        string? origem = null, string? merge = null)
    {
        var autor = indice == 0 ? "Autor Antigo" : "Teste";
        var assunto = indice == 0 ? "fora-do-recorte" : branch;
        var instante = indice == 0 ? 1699913600 : 1700000000 + indice;
        entrada.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\n");
        if (marca is not null) entrada.Append(CultureInfo.InvariantCulture, $"mark :{marca}\n");
        entrada.Append(CultureInfo.InvariantCulture,
            $"committer {autor} <teste@example.test> {instante} +0000\ndata {assunto.Length + 1}\n{assunto}\n");
        if (origem is not null) entrada.Append(CultureInfo.InvariantCulture, $"from {origem}\n");
        if (merge is not null) entrada.Append(CultureInfo.InvariantCulture, $"merge {merge}\n");
        entrada.Append('\n');
    }

    static async Task RodarPaginacaoAsync(IGit git, GitArgs args)
    {
        var resultado = await git.ExecutarAsync(args);
        resultado.EhOk.Should().BeTrue(resultado.EhOk ? "" : resultado.Erro.Causa);
    }

    sealed class GitDaPaginacao : IGit
    {
        readonly GitExecutor _git = GitDeTeste.Criar();

        public const string FalhaSimulada = "falha simulada na pagina";
        public TaskCompletionSource<CancellationToken>? BloquearProximaPagina { get; set; }
        public bool FalharProximaPagina { get; set; }
        public bool FalharProximaFotografia { get; set; }
        public Func<Task>? DepoisDaPagina { get; set; }
        public List<int> RegistrosPorPagina { get; } = [];
        public int Tentativas { get; private set; }
        public int LeiturasDaOrdem { get; private set; }

        public Task<SaidaProcesso> ExecutarBrutoAsync(GitArgs args, CancellationToken cancelar = default) =>
            _git.ExecutarBrutoAsync(args, cancelar);

        public async Task<Resultado<SaidaProcesso>> ExecutarAsync(GitArgs args, CancellationToken cancelar = default)
        {
            if (args.Argumentos[0] == "rev-list") LeiturasDaOrdem++;
            if (args.Argumentos[0] == "for-each-ref" && FalharProximaFotografia)
            {
                FalharProximaFotografia = false;
                return Resultado.Falha<SaidaProcesso>(FalhaSimulada);
            }
            if (args.Argumentos[0] != "log" || !args.Argumentos.Any(a => a is "--max-count" or "--no-walk=unsorted"))
                return await _git.ExecutarAsync(args, cancelar);
            Tentativas++;
            if (FalharProximaPagina)
            {
                FalharProximaPagina = false;
                return Resultado.Falha<SaidaProcesso>(FalhaSimulada);
            }
            if (BloquearProximaPagina is { } bloqueio)
            {
                BloquearProximaPagina = null;
                bloqueio.SetResult(cancelar);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancelar);
            }

            var saida = await _git.ExecutarAsync(args, cancelar);
            if (saida.EhOk) RegistrosPorPagina.Add(saida.Valor.Linhas().Count);
            if (DepoisDaPagina is { } depois)
            {
                DepoisDaPagina = null;
                await depois();
            }
            return saida;
        }
    }
}
