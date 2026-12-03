using GitStation.Core.Operacoes.Decoradores;

namespace GitStation.Core.Operacoes.Push;

internal sealed record PlanoDePush(string Branch, string Head, string Remoto, string Ref, string Url, string ShaRemoto, bool UsaUpstream, bool DefinirUpstream, int Ahead, int Behind)
{
    public string Destino => $"{Remoto}/{Ref[11..]}";

    public bool Nova => ShaRemoto.Length == 0;

    public string Descricao => $"{Destino} ({(Nova ? "nova branch" : ShaRemoto[..9])})";
}

/// <summary>Prepara o destino e envia só a revisão prevista, usando o SHA remoto confirmado como lease.</summary>
public sealed class EnvioParaOrigin(IGit git, IRegrasDeProtecao regras)
{
    public async Task<Resultado<string>> EnviarAsync(string repo, string branch, bool forcar, bool publicarNova, CancellationToken cancelar)
    {
        if (forcar) return Resultado.Falha<string>("O push forçado exige a confirmação da prévia de Push.");
        var plano = await PrepararAsync(repo, branch, "origin", usarUpstream: true, cancelar);
        return plano.EhOk ? await EnviarAsync(repo, plano.Valor, forcar, publicarNova, [], cancelar) : Resultado.Falha<string>(plano.Erro);
    }

    internal async Task<Resultado<PlanoDePush>> PrepararAsync(string repo, string branch, string remoto, bool usarUpstream, CancellationToken cancelar)
    {
        var head = await HeadAsync(repo, branch, cancelar);
        if (head.Length == 0) return Resultado.Falha<PlanoDePush>("a branch não tem commits para enviar");

        var (referencia, definirUpstream) = await DestinoAsync(repo, branch, remoto, usarUpstream, cancelar);
        if (Protegida(branch, referencia)) return Resultado.Falha<PlanoDePush>(Bloqueio);
        var url = await DestinoRemoto.LerUrlDePushAsync(git, repo, remoto, cancelar);
        if (!url.EhOk) return Resultado.Falha<PlanoDePush>(url.Erro);
        var refs = await DestinoRemoto.LerRefsAsync(git, repo, remoto, url.Valor, referencia, cancelar);
        if (!refs.EhOk) return Resultado.Falha<PlanoDePush>(refs.Erro);

        var hash = refs.Valor.GetValueOrDefault(referencia, "");
        var contagem = await ContarAsync(repo, head, remoto, url.Valor, referencia, hash, cancelar);
        return contagem.Mapear(c => new PlanoDePush(branch, head, remoto, referencia, url.Valor, hash, usarUpstream, definirUpstream, c.Ahead, c.Behind));
    }

    internal async Task<Resultado<string>> EnviarAsync(string repo, PlanoDePush plano, bool forcar, bool publicarNova, IReadOnlyList<string> tags, CancellationToken cancelar)
    {
        if (Protegida(plano.Branch, plano.Ref)) return Resultado.Falha<string>(Bloqueio);
        if (!await ContinuaValidoAsync(repo, plano, cancelar))
            return Resultado.Falha<string>("A branch, o commit local ou o destino mudou depois da prévia. Abra o Push novamente.");
        if (plano.Nova && !publicarNova) return Resultado.Falha<string>("a branch ainda não existe no remoto (marque \"publicar branch nova\")");
        if (!forcar && plano.Behind > 0)
            return Resultado.Falha<string>($"o {plano.Remoto} tem {Plural.De(plano.Behind, "commit")} que você não tem", acao: "Faça pull ou rebase antes.");

        // O lease explícito também vincula um push comum à ponta da prévia. O teste de ancestralidade acima impede que ele force uma atualização.
        var destino = await DestinoRemoto.ComandoPushAsync(git, repo, plano.Remoto, plano.Url, cancelar);
        if (!destino.EhOk) return Resultado.Falha<string>(destino.Erro);
        var args = destino.Valor.Args.Opcao($"--force-with-lease={plano.Ref}:{plano.ShaRemoto}");
        var saida = await git.ExecutarBrutoAsync(args.Caminhos([destino.Valor.Nome, $"{plano.Head}:{plano.Ref}", .. tags]), cancelar);
        if (!saida.Sucesso) return Resultado.Falha<string>(Traduzir(saida.TextoErro + "\n" + saida.Texto, plano.Remoto));
        return await ConcluirAsync(repo, plano, cancelar);
    }

    async Task<Resultado<string>> ConcluirAsync(string repo, PlanoDePush plano, CancellationToken cancelar)
    {
        if (!plano.DefinirUpstream) return Resultado.Ok(plano.Nova ? $"branch publicada em {plano.Destino}" : $"enviado para {plano.Destino}");
        var vinculo = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("branch").Opcao("--set-upstream-to=" + plano.Destino).Caminhos([plano.Branch]), cancelar);
        return vinculo.Sucesso
            ? Resultado.Ok(plano.Nova ? $"branch publicada em {plano.Destino} (upstream definido)" : $"enviado para {plano.Destino} (upstream definido)")
            : Resultado.Falha<string>($"push concluído em {plano.Destino}, mas não foi possível configurar o upstream");
    }

    async Task<bool> ContinuaValidoAsync(string repo, PlanoDePush plano, CancellationToken cancelar)
    {
        var branch = await git.ExecutarBrutoAsync(Git.Em(repo).Comando("symbolic-ref").Opcao("--quiet").Argumento("HEAD"), cancelar);
        if (!branch.Sucesso || branch.PrimeiraLinha().Trim() != "refs/heads/" + plano.Branch || await HeadAsync(repo, plano.Branch, cancelar) != plano.Head) return false;
        var url = await DestinoRemoto.LerUrlDePushAsync(git, repo, plano.Remoto, cancelar);
        if (!url.EhOk || url.Valor != plano.Url) return false;
        var (referencia, definirUpstream) = await DestinoAsync(repo, plano.Branch, plano.Remoto, plano.UsaUpstream, cancelar);
        return referencia == plano.Ref && definirUpstream == plano.DefinirUpstream;
    }

    async Task<(string Ref, bool DefinirUpstream)> DestinoAsync(string repo, string branch, string remoto, bool usarUpstream, CancellationToken cancelar)
    {
        var refLocal = "refs/heads/" + branch;
        if (!usarUpstream) return (refLocal, false);
        var args = Git.Em(repo).Comando("for-each-ref").Opcao("--format=%(refname)%09%(upstream:remotename)%09%(upstream:remoteref)").Caminhos([refLocal]);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        var campos = saida.Linhas().Select(l => l.Split('\t')).FirstOrDefault(c => c.Length == 3 && c[0] == refLocal);
        if (campos is [_, var origem, var refUpstream] && origem == remoto && refUpstream.StartsWith("refs/heads/", StringComparison.Ordinal))
            return (refUpstream, false);
        return (refLocal, campos is null || campos[1].Length == 0);
    }

    async Task<Resultado<(int Ahead, int Behind)>> ContarAsync(string repo, string head, string remoto, string url, string referencia, string shaRemoto, CancellationToken cancelar)
    {
        if (shaRemoto.Length == 0) return Resultado.Ok((0, 0));
        var args = Git.Em(repo).Comando("rev-list").Opcao("--left-right").Opcao("--count").Argumento($"{head}...{shaRemoto}");
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        if (!saida.Sucesso)
        {
            if (await DestinoRemoto.BuscarRefAsync(git, repo, remoto, url, referencia, cancelar))
                saida = await git.ExecutarBrutoAsync(args, cancelar);
        }
        var partes = saida.PrimeiraLinha().Split('\t');
        return saida.Sucesso && partes.Length == 2 && int.TryParse(partes[0], out var ahead) && int.TryParse(partes[1], out var behind)
            ? Resultado.Ok((ahead, behind))
            : Resultado.Falha<(int, int)>("não foi possível comparar o commit local com o SHA remoto da prévia");
    }

    async Task<string> HeadAsync(string repo, string branch, CancellationToken cancelar)
    {
        var args = Git.Em(repo).Comando("rev-parse").Opcao("--verify").Opcao("--quiet").Opcao("--end-of-options").Argumento("refs/heads/" + branch);
        var saida = await git.ExecutarBrutoAsync(args, cancelar);
        return saida.Sucesso ? saida.PrimeiraLinha().Trim() : "";
    }

    bool Protegida(string branch, string referencia) => regras.ProtegidaParaPush(branch) || regras.ProtegidaParaPush(referencia[11..]);

    const string Bloqueio = "BLOQUEADO: branch protegida (Configurações > Proteção de branches)";

    static string Traduzir(string texto, string remoto)
    {
        bool Tem(string trecho) => texto.Contains(trecho, StringComparison.OrdinalIgnoreCase);
        if (Tem("stale info")) return $"a referência em {remoto} mudou depois da prévia. Abra o Push novamente.";
        if (Tem("protected branch")) return $"branch protegida em {remoto}";
        if (Tem("non-fast-forward")) return $"{remoto} recusou: há commits novos lá. Faça pull ou rebase antes.";
        if (Tem("could not read from remote") || Tem("permission denied") || Tem("does not appear to be a git repository"))
            return $"sem acesso a {remoto} (chave SSH/credenciais ou rede)";
        return $"{remoto} recusou o push. Consulte a Saída para ver os detalhes.";
    }
}
