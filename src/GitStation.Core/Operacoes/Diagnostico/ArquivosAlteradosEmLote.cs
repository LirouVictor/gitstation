using GitStation.Core.Diff;

namespace GitStation.Core.Operacoes.Diagnostico;

/// <param name="Filtro">Trecho do caminho (sem diferenciar maiúsculas); vazio = todos.</param>
/// <param name="Situacoes">Letras do status (M, A, D, R, ?); vazio = todas.</param>
public sealed record OpcoesDeArquivosAlterados(string Filtro = "", string Situacoes = "");

/// <summary>Arquivos alterados de cada projeto (<c>status --porcelain -uall</c>), com filtro por situação e texto. Só leitura.</summary>
public sealed class ArquivosAlteradosEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git)
    : OperacaoEmLote<OpcoesDeArquivosAlterados, ResultadoDeConsulta>(projetos, dialogos, progresso)
{
    public override string Id => "mais.arquivos-alterados";

    public override string Nome => Mensagens.Ler("ArquivosAlteradosNome");

    protected override async Task<ResultadoDoProjeto<ResultadoDeConsulta>> ExecutarEmProjeto(Projeto projeto, OpcoesDeArquivosAlterados opcoes, CancellationToken cancelar)
    {
        var status = await git.ExecutarAsync(Git.Em(projeto.Caminho).Comando("status").Opcao("--porcelain").Opcao("-uall").Opcao("-z"), cancelar);
        if (!status.EhOk) return ResultadoDoProjeto<ResultadoDeConsulta>.Falha(status.Erro);

        var filtro = opcoes.Filtro.Trim();
        var situacoes = opcoes.Situacoes.ToCharArray();
        var linhas = ArquivoAlterado.LerStatus(status.Valor.Texto)
            .Where(a => situacoes.Length == 0 || a.CodigoStatus.Trim().IndexOfAny(situacoes) >= 0)
            .Where(a => a.Caminho.Contains(filtro, StringComparison.OrdinalIgnoreCase) || a.Antigo?.Contains(filtro, StringComparison.OrdinalIgnoreCase) == true)
            .Select(a => new LinhaDeConsulta($"{a.CodigoStatus.Trim(),-2} {a.Caminho}", Arquivo: a.Caminho))
            .ToList();
        return linhas.Count == 0
            ? ResultadoDoProjeto<ResultadoDeConsulta>.Ok(new([]), Mensagens.Ler("SemAlteracoes"))
            : ResultadoDoProjeto<ResultadoDeConsulta>.Aviso(Plural.De(linhas.Count, "ArquivosAlterados"), new(linhas));
    }
}
