namespace GitStation.Core.Operacoes.Patch;

public sealed partial class AplicarPatch
{
    /// <summary>
    /// <c>git am --3way</c>: um commit por patch, com autor, data e mensagem originais. Parado em conflito, o am fica em
    /// andamento como um rebase: continuar, pular o patch, abortar ou deixar para depois (o menu do projeto retoma).
    /// </summary>
    async Task<ResultadoDoProjeto<ResultadoDeAplicarPatch>> ComCommitAsync(Projeto projeto, PreviaDoPatch previa, string arquivo, CancellationToken cancelar)
    {
        var repo = projeto.Caminho;
        var aplicou = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("am").Opcao("--3way").Argumento(arquivo), cancelar);
        if (aplicou.Sucesso) return Pronto(previa, await CommitsAsync(repo, previa.Head, cancelar), Mensagens.Ler("PatchCommitsCriados"));
        if (!await consultas.AmEmAndamentoAsync(repo, cancelar))
            return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Ler("PatchNaoAplicou"), aplicou.TextoErro.Trim());

        string? aviso = null;
        var pulados = 0;
        while (true)
        {
            cancelar.ThrowIfCancellationRequested();
            var descricao = Mensagens.Formatar("PatchAmConflitoDescricao", await PatchAtualAsync(repo, cancelar));
            var decisao = await resolvedor.DecidirAsync(await ConflitoAsync(projeto, descricao, aviso, true, cancelar), cancelar);
            aviso = null;
            if (decisao == DecisaoDeConflito.Pausar)
                return ResultadoDoProjeto<ResultadoDeAplicarPatch>.Aviso(Mensagens.Ler("PatchAmPausado")) with { InterromperLote = true };
            if (decisao == DecisaoDeConflito.Abortar)
            {
                var abortou = await git.ExecutarAsync(Git.Em(repo).Comando("am").Opcao("--abort"), cancelar);
                return abortou.EhOk ? ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(Mensagens.Ler("PatchAmAbortado"), Mensagens.Ler("BranchVoltou"))
                    : ResultadoDoProjeto<ResultadoDeAplicarPatch>.Falha(abortou.Erro);
            }
            if (decisao == DecisaoDeConflito.Continuar && await consultas.TemConflitoAsync(repo, cancelar))
            {
                aviso = Mensagens.Ler("AindaHaConflitos");
                continue;
            }
            if (decisao == DecisaoDeConflito.Pular) pulados++;
            var passo = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("am").Opcao(decisao == DecisaoDeConflito.Pular ? "--skip" : "--continue"), cancelar);
            if (!await consultas.AmEmAndamentoAsync(repo, cancelar))
            {
                var commits = await CommitsAsync(repo, previa.Head, cancelar);
                return pulados == 0 ? Pronto(previa, commits, Mensagens.Ler("PatchCommitsCriados"))
                    : ResultadoDoProjeto<ResultadoDeAplicarPatch>.Aviso(Mensagens.Formatar("PatchAmComPulados", Plural.De(commits, "Commits"), pulados),
                        new(previa.Arquivos.Count, commits));
            }
            // Ainda em andamento: o próximo patch também parou, ou o --continue foi recusado (o git diz por quê).
            if (!passo.Sucesso && !await consultas.TemConflitoAsync(repo, cancelar)) aviso = UltimaLinha(passo.TextoErro + "\n" + passo.Texto);
        }
    }

    async Task<int> CommitsAsync(string repo, string antes, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("rev-list").Opcao("--count").Opcao("--end-of-options").Argumento(antes.Length > 0 ? antes + "..HEAD" : "HEAD");
        var contagem = await git.ExecutarBrutoAsync(args, cancelar);
        return int.TryParse(contagem.PrimeiraLinha().Trim(), System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    // Assunto do patch em que o am parou: primeira linha de rebase-apply/msg (o git grava antes de aplicar).
    async Task<string> PatchAtualAsync(string repo, CancellationToken cancelar)
    {
        var caminho = (await git.ExecutarBrutoAsync(Git.Em(repo).Comando("rev-parse").Opcao("--git-path").Argumento("rebase-apply/msg"), cancelar)).PrimeiraLinha().Trim();
        var completo = caminho.Length > 0 ? Path.GetFullPath(caminho, repo) : "";
        try
        {
            return File.Exists(completo) ? (await File.ReadAllLinesAsync(completo, cancelar)).FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "" : "";
        }
        catch (IOException) { return ""; }
    }

    static string? UltimaLinha(string texto) =>
        texto.Replace("\r", "", StringComparison.Ordinal).Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !l.StartsWith("hint:", StringComparison.Ordinal));
}
