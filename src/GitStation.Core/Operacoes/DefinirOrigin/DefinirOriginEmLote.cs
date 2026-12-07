using GitStation.Core.Operacoes.Push;

namespace GitStation.Core.Operacoes.DefinirOrigin;

/// <param name="Publicar">Publica no origin (<c>push -u</c>) a branch que ainda não existe lá; sem isso ela é só avisada.</param>
public sealed record OpcoesDeDefinirOrigin(bool Publicar = true);

public sealed record ResultadoDeDefinirOrigin(string Branch, bool Publicada);

/// <summary>
/// Vincula a branch atual (sem upstream) ao origin: se já existe lá, passa a acompanhar <c>origin/&lt;branch&gt;</c>; se não,
/// publica com <c>push -u</c> (a proteção de branches vale). Branch que já tem origin e detached HEAD são ignorados com aviso.
/// </summary>
public sealed class DefinirOriginEmLote(IProjetos projetos, IServicoDeDialogos dialogos, IProgresso progresso, IGit git, ConsultasGit consultas, EnvioParaOrigin envio)
    : OperacaoEmLote<OpcoesDeDefinirOrigin, ResultadoDeDefinirOrigin>(projetos, dialogos, progresso)
{
    public override string Id => "git.definir-origin";

    public override string Nome => Mensagens.Ler("DefinirOriginNome");

    protected override async Task<Previa?> MontarPreviaAsync(OpcoesDeDefinirOrigin opcoes, IReadOnlyList<Projeto> alvo, CancellationToken cancelar)
    {
        var linhas = new List<string>();
        foreach (var projeto in alvo) linhas.Add($"{projeto.Nome}: {await DescreverAsync(projeto.Caminho, opcoes, cancelar)}");
        return new(Mensagens.Ler("DefinirOriginNome"), Mensagens.Ler("DefinirOriginPergunta"), linhas);
    }

    protected override async Task<ResultadoDoProjeto<ResultadoDeDefinirOrigin>> ExecutarEmProjeto(Projeto projeto, OpcoesDeDefinirOrigin opcoes, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Aviso(Mensagens.Ler("DefinirOriginDetached"));
        if (await TemUpstreamAsync(repo, cancelar)) return ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Aviso(Mensagens.Formatar("DefinirOriginJaTem", branch));

        await git.ExecutarBrutoAsync(Git.Em(repo).Comando("fetch").Opcao("--quiet").Argumento("origin").ComTimeout(ConsultasGit.TempoLongo), cancelar);
        if (await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + branch, cancelar))
        {
            var vinculo = await git.ExecutarAsync(Git.Em(repo).Comando("branch").Opcao("--set-upstream-to=origin/" + branch).Argumento(branch), cancelar);
            return vinculo.EhOk
                ? ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Ok(new(branch, false), Mensagens.Formatar("DefinirOriginAcompanha", branch))
                : ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Falha(vinculo.Erro);
        }

        if (!opcoes.Publicar) return ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Aviso(Mensagens.Formatar("DefinirOriginNaoExiste", branch));
        var enviado = await envio.EnviarAsync(repo, branch, forcar: false, publicarNova: true, cancelar);
        return enviado.EhOk
            ? ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Ok(new(branch, true), Mensagens.Formatar("DefinirOriginPublicada", branch))
            : ResultadoDoProjeto<ResultadoDeDefinirOrigin>.Falha(Mensagens.Ler("DefinirOriginNaoPublicou"), enviado.Erro.Causa);
    }

    async Task<string> DescreverAsync(string repo, OpcoesDeDefinirOrigin opcoes, CancellationToken cancelar)
    {
        var branch = await consultas.BranchAtualAsync(repo, cancelar);
        if (branch.Length == 0) return Mensagens.Ler("DefinirOriginDetachedIgnorado");
        if (await TemUpstreamAsync(repo, cancelar)) return Mensagens.Formatar("DefinirOriginJaTemNada", branch);
        if (await consultas.RefExisteAsync(repo, "refs/remotes/origin/" + branch, cancelar)) return Mensagens.Formatar("DefinirOriginAcompanha", branch);
        return opcoes.Publicar ? Mensagens.Formatar("DefinirOriginSeraPublicada", branch) : Mensagens.Formatar("DefinirOriginIgnorada", branch);
    }

    async Task<bool> TemUpstreamAsync(string repo, CancellationToken cancelar) =>
        (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--abbrev-ref").Opcao("--symbolic-full-name").Argumento("@{u}"), cancelar)).Sucesso;
}
