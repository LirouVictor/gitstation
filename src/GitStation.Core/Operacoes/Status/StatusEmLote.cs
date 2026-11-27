using GitStation.Core.Diff;
using GitStation.Core.Operacoes.Diagnostico;

namespace GitStation.Core.Operacoes.Status;

public sealed record OpcoesDeStatus;

/// <summary>Projeto limpo é ok; com arquivos alterados, aviso.</summary>
public sealed class StatusEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git)
    : OperacaoEmLote<OpcoesDeStatus, ResultadoDeConsulta>(projetos, dialogos, progresso)
{
    public override string Id => "git.status";

    public override string Nome => "Status";

    protected override async Task<ResultadoDoProjeto<ResultadoDeConsulta>> ExecutarEmProjeto(Projeto projeto, OpcoesDeStatus opcoes, CancellationToken cancelar)
    {
        var status = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("status").Opcao("-s").Opcao("-z").Opcao("-uall"), cancelar);
        if (!status.EhOk) return ResultadoDoProjeto<ResultadoDeConsulta>.Falha(status.Erro);

        var arquivos = ArquivoAlterado.LerStatus(status.Valor.Texto)
            .Select(a => new LinhaDeConsulta($"{a.CodigoStatus} {a.Caminho}", Arquivo: a.Caminho)).ToArray();
        return arquivos.Length == 0
            ? ResultadoDoProjeto<ResultadoDeConsulta>.Ok(new(arquivos), "sem alterações")
            : ResultadoDoProjeto<ResultadoDeConsulta>.Aviso(Plural.De(arquivos.Length, "arquivo alterado", "arquivos alterados"), new(arquivos));
    }
}
