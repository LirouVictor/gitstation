using GitStation.Core.Operacoes.Decoradores;
using GitStation.Core.Operacoes.Push;

namespace GitStation.Core.Operacoes.Ferramentas;

public sealed record OpcoesDePushMulti(IReadOnlyList<string> Remotes, bool Tags = false, bool Forcar = false)
{
    internal IReadOnlyList<PreviaDePushMulti> Previa { get; init; } = [];
}

internal sealed record PreviaDePushMulti(Projeto Projeto, string Branch, string Aviso, IReadOnlyDictionary<string, Resultado<PlanoDePush>> Remotos, IReadOnlyList<string> Tags);

public sealed record ResultadoDePushMulti(IReadOnlyList<string> Enviados);

/// <summary>Push do commit indicado na prévia para cada destino aprovado. Erros ficam no respectivo remote e projeto.</summary>
public sealed class PushMultiRemotoEmLote(
    IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, IRegrasDeProtecao regras, EnvioParaOrigin envio)
    : OperacaoEmLote<OpcoesDePushMulti, ResultadoDePushMulti>(projetos, dialogos, progresso)
{
    public override string Id => "ferramentas.push-multi";

    public override string Nome => Mensagens.Ler("MultiRemotoNome");

    protected override Erro? Validar(OpcoesDePushMulti opcoes, IReadOnlyList<Projeto> alvo) =>
        opcoes.Remotes.Count == 0 ? new Erro(Mensagens.Ler("MultiRemotoInforme")) : base.Validar(opcoes, alvo);

    protected override async Task<OpcoesDePushMulti> PrepararOpcoesAsync(OpcoesDePushMulti opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var lista = new List<PreviaDePushMulti>();
        foreach (var projeto in alvo) lista.Add(await PrepararAsync(projeto, opcoes, cancelar));
        return opcoes with { Previa = lista };
    }

    protected override Task<Previa?> MontarPreviaAsync(OpcoesDePushMulti opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar) =>
        Task.FromResult<Previa?>(new Previa(opcoes.Forcar ? Mensagens.Ler("MultiRemotoForcado") : Nome,
            opcoes.Forcar ? Mensagens.Ler("MultiRemotoReescrito")
                : Mensagens.Ler("MultiRemotoConfira"), [.. opcoes.Previa.SelectMany(Descrever)]));

    protected override async Task<ResultadoDoProjeto<ResultadoDePushMulti>> ExecutarEmProjeto(Projeto projeto, OpcoesDePushMulti opcoes, CancellationToken cancelar)
    {
        var previa = opcoes.Previa.Single(p => p.Projeto.Caminho == projeto.Caminho);
        if (previa.Aviso.Length > 0) return ResultadoDoProjeto<ResultadoDePushMulti>.Aviso(previa.Aviso);
        var andamento = await consultas.OperacaoEmAndamentoAsync(projeto.Caminho, cancelar);
        if (andamento.Length > 0) return ResultadoDoProjeto<ResultadoDePushMulti>.Aviso(andamento);

        var (ok, falhas) = (new List<string>(), new List<string>());
        foreach (var (remoto, plano) in previa.Remotos)
        {
            var push = plano.EhOk
                ? await envio.EnviarAsync(projeto.Caminho, plano.Valor, opcoes.Forcar, publicarNova: true, previa.Tags, cancelar)
                : Resultado.Falha<string>(plano.Erro);
            if (push.EhOk) ok.Add(remoto); else falhas.Add($"{remoto}: {push.Erro.Causa}");
        }

        var dados = new ResultadoDePushMulti(ok);
        var texto = (ok.Count > 0 ? Mensagens.Formatar("MultiRemotoEnviada", previa.Branch, string.Join(", ", ok)) : Mensagens.Formatar("MultiRemotoNaoEnviada", previa.Branch)) + (falhas.Count > 0 ? Mensagens.Formatar("MultiRemotoFalhou", string.Join("; ", falhas)) : "");
        return falhas.Count == 0 ? ResultadoDoProjeto<ResultadoDePushMulti>.Ok(dados, texto) : ResultadoDoProjeto<ResultadoDePushMulti>.Falha(texto) with { Dados = dados };
    }

    async Task<PreviaDePushMulti> PrepararAsync(Projeto projeto, OpcoesDePushMulti opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        var remotos = new Dictionary<string, Resultado<PlanoDePush>>(StringComparer.Ordinal);
        if (branch.Length == 0) return new(projeto, branch, Mensagens.Ler("PushDetachedIgnorado"), remotos, []);
        if (regras.ProtegidaParaPush(branch)) return new(projeto, branch, Mensagens.Formatar("PushBloqueado", branch), remotos, []);

        var tags = Array.Empty<string>();
        if (opcoes.Tags)
        {
            var args = Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(objectname):%(refname)").Argumento("refs/tags");
            var saida = await git.ExecutarBrutoAsync(args, cancelar);
            if (!saida.Sucesso) return new(projeto, branch, Mensagens.Ler("MultiRemotoSemTags"), remotos, []);
            tags = [.. saida.Linhas()];
        }
        foreach (var remoto in opcoes.Remotes.Distinct(StringComparer.Ordinal))
            remotos[remoto] = await envio.PrepararAsync(repo, branch, remoto, usarUpstream: false, cancelar);
        return new(projeto, branch, "", remotos, tags);
    }

    static IEnumerable<string> Descrever(PreviaDePushMulti previa)
    {
        if (previa.Aviso.Length > 0) return [$"{previa.Projeto.Nome}: {previa.Aviso}"];
        var tags = previa.Tags.Count > 0 ? $" + {Plural.De(previa.Tags.Count, "Tags")}" : "";
        return previa.Remotos.Select(p => $"{previa.Projeto.Nome}: {(p.Value.EhOk ? p.Value.Valor.Descricao + tags : p.Value.Erro.Causa)}");
    }
}
